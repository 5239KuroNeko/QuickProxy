using System.IO;
using QuickProxy.App.Models;
using QuickProxy.App.Services;
using QuickProxy.App.ViewModels;
using QuickProxy.Core.Configuration;
using QuickProxy.Core.Contracts;
using QuickProxy.Core.Launching;
using QuickProxy.Windows.Files;
using Resources = QuickProxy.App.Properties.Resources;

namespace QuickProxy.App.Controller;

/// <summary>
/// UI-independent application shell. It owns the tray menu state, environment
/// command/launch actions, settings save hand-off, and the verified exit sequence.
/// Coordinator callbacks are marshalled with <see cref="IUiDispatcher.Post"/>
/// (BeginInvoke in production); no synchronous dispatcher call happens while a
/// coordinator lock is held.
/// </summary>
public sealed class AppController : ITrayCommandHost, ISettingsShell, IDisposable
{
    private static readonly TimeSpan ErrorThrottle = TimeSpan.FromSeconds(5);

    private readonly IConfigStore _store;
    private readonly IProxyControl _proxy;
    private readonly IProcessLauncher _launcher;
    private readonly IClipboardService _clipboard;
    private readonly ITrayIcon _tray;
    private readonly IUserNotifier _notifier;
    private readonly NonFatalErrorReporter _warnings;
    private readonly IUiDispatcher _dispatcher;
    private readonly ISettingsWindowService _settingsWindows;
    private readonly IAppShutdown _shutdown;
    private readonly IFilePickerService _filePicker;
    private readonly IAutoStartService _autoStart;
    private readonly IFileSystem _fileSystem;
    private readonly bool _showFirstUseNotice;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly SemaphoreSlim _exitGate = new(1, 1);

    private AppConfig _config;
    private ProxySnapshot? _snapshot;
    private SettingsViewModel? _settings;
    private bool _disposed;
    private bool _exitSucceeded;

    public AppController(
        AppConfig config,
        IConfigStore store,
        IProxyControl proxy,
        IProcessLauncher launcher,
        IClipboardService clipboard,
        ITrayIcon tray,
        IUserNotifier notifier,
        NonFatalErrorReporter warnings,
        IUiDispatcher dispatcher,
        ISettingsWindowService settingsWindows,
        IAppShutdown shutdown,
        IFilePickerService filePicker,
        IAutoStartService? autoStart = null,
        IFileSystem? fileSystem = null,
        bool showFirstUseNotice = false)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(proxy);
        ArgumentNullException.ThrowIfNull(launcher);
        ArgumentNullException.ThrowIfNull(clipboard);
        ArgumentNullException.ThrowIfNull(tray);
        ArgumentNullException.ThrowIfNull(notifier);
        ArgumentNullException.ThrowIfNull(warnings);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(settingsWindows);
        ArgumentNullException.ThrowIfNull(shutdown);
        ArgumentNullException.ThrowIfNull(filePicker);

        _config = config;
        _store = store;
        _proxy = proxy;
        _launcher = launcher;
        _clipboard = clipboard;
        _tray = tray;
        _notifier = notifier;
        _warnings = warnings;
        _dispatcher = dispatcher;
        _settingsWindows = settingsWindows;
        _shutdown = shutdown;
        _filePicker = filePicker;
        _autoStart = autoStart ?? new AutoStartManager();
        _fileSystem = fileSystem ?? new PhysicalFileSystem();
        _showFirstUseNotice = showFirstUseNotice;

        Menu = new TrayMenuViewModel(config, snapshot: null);

        _proxy.SnapshotChanged += OnProxySnapshotChanged;
        _proxy.ReadFailed += OnProxyReadFailed;
        _proxy.OperationFailed += OnProxyOperationFailed;

        _tray.AttachCommands(this);
        _tray.Update(Menu);
    }

    public TrayMenuViewModel Menu { get; private set; }

    /// <summary>The newest menu model, used to rebuild the quick panel.</summary>
    TrayMenuViewModel ITrayCommandHost.CurrentMenu => Menu;

    /// <summary>
    /// The command surface the settings and panel view models drive. Exposing the
    /// controller itself keeps a single authority over proxy writes: there is no
    /// second path that could bypass the coordinator's confirmation flow.
    /// </summary>
    ISettingsShell ITrayCommandHost.Shell => this;

    public void Start()
    {
        if (_disposed)
        {
            return;
        }

        // Never await a prompt here: the tray/menu must already exist, and the
        // initial read may ask the user about an already-enabled external proxy.
        _ = InitializeAsync();

        if (_showFirstUseNotice)
        {
            // First run (no configuration document at all): surface settings with
            // its limitations card once. Read-only; the user still has to save,
            // and startup never writes defaults behind their back.
            ShowSettings();

            // The redesign changed what a tray click does, so the first run also
            // says so once instead of leaving the user to discover it.
            _notifier.ShowInfo(Resources.TrayFirstRunSingleClickHint);
        }
    }

    public SettingsViewModel CreateSettingsViewModel()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_settings is not null)
        {
            return _settings;
        }

        _settings = new SettingsViewModel(
            _config,
            _store,
            ApplySavedConfigurationAsync,
            _notifier,
            _filePicker,
            _autoStart,
            // The shell is required for every command on the redesigned pages:
            // without it the status card's primary button, refresh, copy and
            // launch all resolve to no-ops and the pages only look wired up.
            this,
            _fileSystem);

        // The initial read is asynchronous and usually lands before the window
        // is ever opened; inject the current snapshot now so the status card
        // shows the real state immediately instead of waiting for the next read.
        if (_snapshot is { } snapshot)
        {
            _settings.OnSystemSnapshotChanged(snapshot);
        }
        else
        {
            _settings.OnSystemReadFailed();
        }

        return _settings;
    }

    public async Task ToggleProxyAsync()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            if (Menu.IsUnknown)
            {
                // An unknown state means the last read failed. Do not guess and
                // flip the proxy; retry the read so the next click acts on truth.
                await _proxy.RefreshAsync(CurrentEndpoint(), _lifetime.Token).ConfigureAwait(true);
                return;
            }

            await _proxy.ToggleAsync(CurrentEndpoint(), _lifetime.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested || _disposed)
        {
            // Application shutdown cancelled the action.
        }
        catch (Exception exception)
        {
            _notifier.ShowError(Resources.ErrorToggleProxyFailed.Replace("{0}", exception.Message, StringComparison.Ordinal));
        }
    }

    public async Task CopyCommandAsync(ShellKind shellKind)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            var command = ShellCommandBuilder.Build(shellKind, CurrentEndpoint(), CurrentNoProxy());
            _clipboard.SetText(command);
            _notifier.ShowInfo(Resources.InfoCommandCopied.Replace("{0}", ShellDisplayName(shellKind), StringComparison.Ordinal));
        }
        catch (Exception exception)
        {
            _notifier.ShowError(Resources.ErrorCopyCommandFailed.Replace("{0}", exception.Message, StringComparison.Ordinal));
        }
    }

    public async Task LaunchCmdAsync()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            _launcher.Start(LaunchSpecFactory.ForCmd(CurrentEndpoint(), CurrentNoProxy()));
            await Task.CompletedTask.ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _notifier.ShowError(Resources.ErrorLaunchCmdFailed.Replace("{0}", exception.Message, StringComparison.Ordinal));
        }
    }

    public async Task LaunchApplicationAsync(AppEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (_disposed)
        {
            return;
        }

        try
        {
            _launcher.Start(LaunchSpecFactory.ForApplication(entry, CurrentEndpoint(), CurrentNoProxy()));
            await Task.CompletedTask.ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _notifier.ShowError(
                Resources.ErrorLaunchApplicationFailed
                    .Replace("{0}", entry.Name, StringComparison.Ordinal)
                    .Replace("{1}", exception.Message, StringComparison.Ordinal));
        }
    }

    public void ShowSettings() => ShowSettings(SettingsPage.Overview);

    public void ShowSettings(SettingsPage page)
    {
        if (_disposed)
        {
            return;
        }

        var viewModel = CreateSettingsViewModel();
        viewModel.UpdateSystemSnapshot(_snapshot);
        _settingsWindows.ShowSettings(viewModel, page);
    }

    /// <inheritdoc />
    public void ShowQuickPanel()
    {
        if (_disposed)
        {
            return;
        }

        _tray.ToggleQuickPanel();
    }

    /// <inheritdoc />
    public Task RefreshProxyAsync() => ((ISettingsShell)this).RefreshProxyStateAsync(_lifetime.Token);

    /// <summary>
    /// Re-reads the system proxy state on behalf of the panel or settings page.
    /// A failure surfaces as unknown through the normal ReadFailed callback.
    /// </summary>
    async Task ISettingsShell.RefreshProxyStateAsync(CancellationToken cancellationToken)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            await _proxy.RefreshAsync(CurrentEndpoint(), cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested || _disposed)
        {
            // Shutdown or an explicit cancel; the snapshot keeps its last value.
        }
        catch (Exception exception)
        {
            _warnings.Report(
                "read",
                Resources.ErrorProxyReadFailed.Replace("{0}", exception.Message, StringComparison.Ordinal),
                UserNotificationKind.Error,
                ErrorThrottle);
        }
    }

    /// <summary>Retries the read when the state is unknown; otherwise toggles.</summary>
    async Task ISettingsShell.ToggleProxyAsync(CancellationToken cancellationToken)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            if (Menu.IsUnknown)
            {
                await _proxy.RefreshAsync(CurrentEndpoint(), cancellationToken).ConfigureAwait(true);
                return;
            }

            await _proxy.ToggleAsync(CurrentEndpoint(), cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested || _disposed)
        {
            // Shutdown cancelled the action.
        }
        catch (Exception exception)
        {
            _notifier.ShowError(Resources.ErrorToggleProxyFailed.Replace("{0}", exception.Message, StringComparison.Ordinal));
        }
    }

    Task ISettingsShell.CopyCommandAsync(ShellKind shellKind) => CopyCommandAsync(shellKind);

    Task ISettingsShell.LaunchApplicationAsync(AppEntry entry) => LaunchApplicationAsync(entry);

    /// <summary>
    /// Applies a theme choice immediately so the page previews it before saving.
    /// The preference is persisted only through the normal save path.
    /// </summary>
    void ISettingsShell.ApplyThemePreview(WindowThemePreference preference) =>
        Theming.ThemeTokens.ApplySavedPreference(preference);

    async Task ISettingsShell.RequestExitAsync(CancellationToken cancellationToken) =>
        _ = await RequestExitAsync(cancellationToken).ConfigureAwait(true);

    public async Task ToggleAutoStartAsync()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            var current = _autoStart.IsEnabled();
            if (current)
            {
                _autoStart.Disable();
                _notifier.ShowInfo(Resources.AutoStartDisabled);
            }
            else
            {
                _autoStart.Enable(Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "QuickProxy.App.exe"), _config.AutoStartDelay);
                _notifier.ShowInfo(Resources.AutoStartEnabled);
            }

            // Keep the in-memory config in sync so the settings window and tray
            // menu always reflect the same state regardless of which entry point
            // made the change.
            _config = _config with { AutoStart = !current };

            // Refresh menu to update checkmark.
            UpdateMenu();
        }
        catch (Exception exception)
        {
            _notifier.ShowError(Resources.AutoStartError.Replace("{0}", exception.Message, StringComparison.Ordinal));
        }
    }

    public async Task RequestExitAsync()
    {
        try
        {
            _ = await RequestExitAsync(_lifetime.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // Shutdown cancelled the attempt; the app remains open.
        }
    }

    public async Task<bool> RequestExitAsync(CancellationToken cancellationToken)
    {
        if (_disposed || _exitSucceeded)
        {
            return _exitSucceeded;
        }

        await _exitGate.WaitAsync(cancellationToken).ConfigureAwait(true);
        try
        {
            if (_exitSucceeded)
            {
                return true;
            }

            bool disabled;
            try
            {
                disabled = await _proxy.TryExitAsync(cancellationToken).ConfigureAwait(true);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return false;
            }
            catch (Exception exception)
            {
                _notifier.ShowError(Resources.ErrorExitFailed.Replace("{0}", exception.Message, StringComparison.Ordinal));
                return false;
            }

            if (!disabled)
            {
                var detail = _proxy.LastExitFailure?.Message;
                _notifier.ShowError(
                    Resources.ErrorExitProxyVerificationFailed +
                    (string.IsNullOrWhiteSpace(detail) ? string.Empty : $" {detail}"));
                return false;
            }

            _exitSucceeded = true;
            _settingsWindows.PrepareForShutdown();
            _shutdown.Shutdown();
            return true;
        }
        finally
        {
            _exitGate.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _lifetime.Cancel();

        _proxy.SnapshotChanged -= OnProxySnapshotChanged;
        _proxy.ReadFailed -= OnProxyReadFailed;
        _proxy.OperationFailed -= OnProxyOperationFailed;

        _proxy.Dispose();
        _tray.Dispose();

        _exitGate.Dispose();
        _lifetime.Dispose();
    }

    private async Task InitializeAsync()
    {
        try
        {
            await _proxy.RefreshAsync(CurrentEndpoint(), _lifetime.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // Application shutdown.
        }
        catch (Exception exception)
        {
            _warnings.Report(
                "read",
                Resources.ErrorProxyReadFailed.Replace("{0}", exception.Message, StringComparison.Ordinal),
                UserNotificationKind.Error,
                ErrorThrottle);
        }
    }

    private async Task ApplySavedConfigurationAsync(AppConfig config, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(config);

        _config = config;
        UpdateMenu();

        try
        {
            // Must happen immediately after a successful save: NoteEndpoint inside
            // RefreshAsync invalidates any older confirmation with the old address.
            await _proxy.RefreshAsync(
                ProxyEndpoint.Parse(config.ProxyAddress),
                cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _warnings.Report(
                "save-refresh",
                Resources.WarningSavedButRefreshFailed.Replace("{0}", exception.Message, StringComparison.Ordinal),
                UserNotificationKind.Warning,
                ErrorThrottle);
        }
    }

    private void OnProxySnapshotChanged(ProxySnapshot snapshot)
    {
        _dispatcher.Post(() =>
        {
            if (_disposed)
            {
                return;
            }

            _snapshot = snapshot;
            _warnings.Reset("read");
            UpdateMenu();
            // Keep the open settings window in step with reality: the status
            // card must reflect the newest read, and must never sit on the
            // initial null snapshot forever.
            _settings?.OnSystemSnapshotChanged(snapshot);
        });
    }

    private void OnProxyReadFailed(Exception exception)
    {
        _dispatcher.Post(() =>
        {
            if (_disposed)
            {
                return;
            }

            // Unknown is a real state: never keep the old enabled icon/address.
            _snapshot = null;
            UpdateMenu();
            // The settings status card must drop any shown address too, never
            // keep rendering the previous one as if it were current.
            _settings?.OnSystemReadFailed();
            _warnings.Report(
                "read",
                Resources.ErrorProxyReadFailed.Replace("{0}", exception.Message, StringComparison.Ordinal),
                UserNotificationKind.Error,
                ErrorThrottle);
        });
    }

    private void OnProxyOperationFailed(Exception exception)
    {
        _dispatcher.Post(() =>
        {
            if (_disposed)
            {
                return;
            }

            _warnings.Report(
                "operation",
                Resources.ErrorProxyOperationFailed.Replace("{0}", exception.Message, StringComparison.Ordinal),
                UserNotificationKind.Error,
                ErrorThrottle);
        });
    }

    private void UpdateMenu()
    {
        Menu = new TrayMenuViewModel(_config, _snapshot, _autoStart.IsEnabled());
        _tray.Update(Menu);
    }

    private ProxyEndpoint CurrentEndpoint() => ProxyEndpoint.Parse(_config.ProxyAddress);

    private string CurrentNoProxy() => _config.NoProxy;

    private static string ShellDisplayName(ShellKind shellKind) => shellKind switch
    {
        ShellKind.PowerShell => "PowerShell",
        ShellKind.Cmd => "CMD",
        ShellKind.GitBash => "Git Bash",
        _ => throw new ArgumentOutOfRangeException(nameof(shellKind), shellKind, "Unknown shell kind."),
    };
}
