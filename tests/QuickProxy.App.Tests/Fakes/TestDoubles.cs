using System.Collections.Concurrent;
using QuickProxy.App.Controller;
using QuickProxy.App.Lifecycle;
using QuickProxy.App.Models;
using QuickProxy.App.Services;
using QuickProxy.App.ViewModels;
using QuickProxy.Core.Configuration;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Tests.Fakes;

internal sealed class ImmediateDispatcher : IUiDispatcher
{
    public int PostCount { get; private set; }

    public int InvokeAsyncCount { get; private set; }

    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        PostCount++;
        action();
    }

    public Task InvokeAsync(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        InvokeAsyncCount++;
        action();
        return Task.CompletedTask;
    }
}

/// <summary>
/// Dispatcher with a real dedicated pump thread. Actions only run when the test
/// pumps, so a "between setup and completion" window can be reproduced without
/// sleeps. <see cref="DeferInvokeCompletion"/> additionally keeps the task
/// returned by <see cref="InvokeAsync"/> pending after its action ran.
/// </summary>
internal sealed class QueuedDispatcher : IUiDispatcher, IDisposable
{
    private readonly BlockingCollection<Action> _queue = new();
    private readonly Thread _thread;
    private readonly object _deferredGate = new();
    private readonly List<TaskCompletionSource> _deferred = [];
    private readonly ManualResetEventSlim _resume;
    private bool _disposed;

    public QueuedDispatcher(bool startPaused = false)
    {
        _resume = new ManualResetEventSlim(!startPaused);

        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            DispatcherThreadId = Environment.CurrentManagedThreadId;
            ready.Set();
            foreach (var action in _queue.GetConsumingEnumerable())
            {
                _resume.Wait();
                action();
            }
        })
        {
            IsBackground = true,
            Name = "QuickProxy test dispatcher",
        };
        _thread.Start();

        if (!ready.Wait(TimeSpan.FromSeconds(5)))
        {
            throw new InvalidOperationException("The test dispatcher thread did not start.");
        }
    }

    public int DispatcherThreadId { get; private set; }

    public bool DeferInvokeCompletion { get; set; }

    public void Resume() => _resume.Set();

    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _queue.Add(action);
    }

    public Task InvokeAsync(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Add(() =>
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
                return;
            }

            if (DeferInvokeCompletion)
            {
                lock (_deferredGate)
                {
                    _deferred.Add(completion);
                }

                return;
            }

            completion.TrySetResult();
        });

        return completion.Task;
    }

    public void Pump(TimeSpan? timeout = null)
    {
        using var done = new ManualResetEventSlim();
        _queue.Add(done.Set);
        Assert.True(
            done.Wait(timeout ?? TimeSpan.FromSeconds(5)),
            "The test dispatcher did not process the queued work in time.");
    }

    public void CompleteDeferredInvokes()
    {
        TaskCompletionSource[] pending;
        lock (_deferredGate)
        {
            pending = [.. _deferred];
            _deferred.Clear();
        }

        foreach (var completion in pending)
        {
            completion.TrySetResult();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _resume.Set();
        _queue.CompleteAdding();
        _thread.Join(TimeSpan.FromSeconds(5));
        _resume.Dispose();
    }
}

internal sealed class RecordingNotifier : IUserNotifier
{
    public List<(UserNotificationKind Kind, string Message)> Messages { get; } = [];

    public void ShowInfo(string message) => Messages.Add((UserNotificationKind.Info, message));

    public void ShowWarning(string message) => Messages.Add((UserNotificationKind.Warning, message));

    public void ShowError(string message) => Messages.Add((UserNotificationKind.Error, message));
}

/// <summary>
/// Command surface for the settings/panel view models. Records every request so
/// a test can assert the UI reached exactly one authority without touching a
/// registry, a process, or the clipboard.
/// </summary>
internal sealed class RecordingSettingsShell : ISettingsShell
{
    public List<ProxySnapshot?> Refreshes { get; } = [];

    public int ToggleCalls { get; private set; }

    public List<ShellKind> CopiedShells { get; } = [];

    public List<AppEntry> Launched { get; } = [];

    public List<SettingsPage> ShownPages { get; } = [];

    public List<WindowThemePreference> AppliedThemes { get; } = [];

    public int ExitCalls { get; private set; }

    public ProxySnapshot? SnapshotToReturn { get; set; }

    public Task RefreshProxyStateAsync(CancellationToken cancellationToken)
    {
        Refreshes.Add(SnapshotToReturn);
        return Task.CompletedTask;
    }

    public Task ToggleProxyAsync(CancellationToken cancellationToken)
    {
        ToggleCalls++;
        return Task.CompletedTask;
    }

    public Task CopyCommandAsync(ShellKind shellKind)
    {
        CopiedShells.Add(shellKind);
        return Task.CompletedTask;
    }

    public Task LaunchApplicationAsync(AppEntry entry)
    {
        Launched.Add(entry);
        return Task.CompletedTask;
    }

    public void ShowSettings(SettingsPage page) => ShownPages.Add(page);

    public void ApplyThemePreview(WindowThemePreference preference) => AppliedThemes.Add(preference);

    public Task RequestExitAsync(CancellationToken cancellationToken)
    {
        ExitCalls++;
        return Task.CompletedTask;
    }
}

/// <summary>
/// Confirmation surface that answers from a preset outcome and records what it
/// was asked, so destructive UI paths stay testable without a modal window.
/// </summary>
internal sealed class RecordingConfirmation : IConfirmationService
{
    public ConfirmationOutcome Outcome { get; set; } = ConfirmationOutcome.Cancel;

    public List<(string Heading, string Body)> Requests { get; } = [];

    public ConfirmationOutcome Confirm(
        string heading,
        string body,
        string primaryText,
        string secondaryText)
    {
        Requests.Add((heading, body));
        return Outcome;
    }
}

internal sealed class RecordingClipboard : IClipboardService
{
    public string? Text { get; private set; }

    public bool ThrowOnSet { get; set; }

    public void SetText(string text)
    {
        if (ThrowOnSet)
        {
            throw new InvalidOperationException("Clipboard is busy.");
        }

        Text = text;
    }
}

internal sealed class RecordingLauncher : IProcessLauncher
{
    public List<LaunchSpec> Specs { get; } = [];

    public Exception? ThrowOnStart { get; set; }

    public void Start(LaunchSpec spec)
    {
        if (ThrowOnStart is not null)
        {
            throw ThrowOnStart;
        }

        Specs.Add(spec);
    }
}

internal sealed class RecordingTray : ITrayIcon
{
    public ITrayCommandHost? Host { get; private set; }

    public List<TrayMenuViewModel> Updates { get; } = [];

    public List<(string Message, UserNotificationKind Kind)> Balloons { get; } = [];

    public int QuickPanelToggles { get; private set; }

    public bool Disposed { get; private set; }

    public TrayMenuViewModel? LastMenu => Updates.Count == 0 ? null : Updates[^1];

    public void AttachCommands(ITrayCommandHost host) => Host = host;

    public void Update(TrayMenuViewModel menu) => Updates.Add(menu);

    public void ShowBalloon(string message, UserNotificationKind kind) => Balloons.Add((message, kind));

    public void ToggleQuickPanel() => QuickPanelToggles++;

    public void CloseQuickPanel() => QuickPanelToggles = 0;

    public void Dispose() => Disposed = true;
}

internal sealed class RecordingSettingsWindowService : ISettingsWindowService
{
    public List<SettingsViewModel> Shown { get; } = [];

    public List<SettingsPage> Pages { get; } = [];

    public bool PreparedForShutdown { get; private set; }

    public void ShowSettings(SettingsViewModel viewModel) => ShowSettings(viewModel, SettingsPage.Overview);

    public void ShowSettings(SettingsViewModel viewModel, SettingsPage page)
    {
        Shown.Add(viewModel);
        Pages.Add(page);
    }

    public void PrepareForShutdown() => PreparedForShutdown = true;
}

internal sealed class RecordingShutdown : IAppShutdown
{
    public int Count { get; private set; }

    public Action? OnShutdown { get; set; }

    public void Shutdown()
    {
        Count++;
        OnShutdown?.Invoke();
    }
}

internal sealed class RecordingFilePicker : IFilePickerService
{
    public string? ExecutableToReturn { get; set; }

    public string? FolderToReturn { get; set; }

    public Exception? ThrowOnExecutable { get; set; }

    public Exception? ThrowOnFolder { get; set; }

    public int ExecutableCalls { get; private set; }

    public int FolderCalls { get; private set; }

    public string? LastInitialExecutablePath { get; private set; }

    public string? LastInitialFolderPath { get; private set; }

    public System.Windows.Window? LastOwner { get; private set; }

    public string? PickExecutable(string? initialPath, System.Windows.Window? owner = null)
    {
        ExecutableCalls++;
        LastInitialExecutablePath = initialPath;
        LastOwner = owner;
        if (ThrowOnExecutable is not null)
        {
            throw ThrowOnExecutable;
        }

        return ExecutableToReturn;
    }

    public string? PickFolder(string? initialPath, System.Windows.Window? owner = null)
    {
        FolderCalls++;
        LastInitialFolderPath = initialPath;
        LastOwner = owner;
        if (ThrowOnFolder is not null)
        {
            throw ThrowOnFolder;
        }

        return FolderToReturn;
    }
}

internal sealed class RecordingRecoveryPrompt : IConfigurationRecoveryPrompt
{
    public Queue<ConfigurationRecoveryChoice> Choices { get; } = new();

    public List<ConfigurationException> Asked { get; } = [];

    public Task<ConfigurationRecoveryChoice> AskAsync(
        ConfigurationException failure,
        CancellationToken cancellationToken)
    {
        Asked.Add(failure);
        if (Choices.Count == 0)
        {
            throw new InvalidOperationException("No recovery choice was configured for the test.");
        }

        return Task.FromResult(Choices.Dequeue());
    }
}

internal sealed class RecordingProxyControl : IProxyControl
{
    public event Action<ProxySnapshot>? SnapshotChanged;

    public event Action<Exception>? ReadFailed;

    public event Action<Exception>? OperationFailed;

    public List<ProxyEndpoint> RefreshCalls { get; } = [];

    public List<ProxyEndpoint> ToggleCalls { get; } = [];

    public int ExitCalls { get; private set; }

    public bool ExitResult { get; set; } = true;

    public Exception? ExitException { get; set; }

    public Func<ProxyEndpoint, CancellationToken, Task>? RefreshHandler { get; set; }

    public Func<ProxyEndpoint, CancellationToken, Task>? ToggleHandler { get; set; }

    public Action? OnExit { get; set; }

    public Exception? LastExitFailure { get; set; }

    public bool Disposed { get; private set; }

    public Task RefreshAsync(ProxyEndpoint endpoint, CancellationToken cancellationToken)
    {
        RefreshCalls.Add(endpoint);
        return RefreshHandler?.Invoke(endpoint, cancellationToken) ?? Task.CompletedTask;
    }

    public Task ToggleAsync(ProxyEndpoint endpoint, CancellationToken cancellationToken)
    {
        ToggleCalls.Add(endpoint);
        return ToggleHandler?.Invoke(endpoint, cancellationToken) ?? Task.CompletedTask;
    }

    public Task<bool> TryExitAsync(CancellationToken cancellationToken)
    {
        ExitCalls++;
        OnExit?.Invoke();
        if (ExitException is not null)
        {
            throw ExitException;
        }

        return Task.FromResult(ExitResult);
    }

    public void RaiseSnapshot(ProxySnapshot snapshot) => SnapshotChanged?.Invoke(snapshot);

    public void RaiseReadFailed(Exception exception) => ReadFailed?.Invoke(exception);

    public void RaiseOperationFailed(Exception exception) => OperationFailed?.Invoke(exception);

    public void Dispose()
    {
        Disposed = true;
        SnapshotChanged = null;
        ReadFailed = null;
        OperationFailed = null;
    }
}

internal sealed class RecordingConfigStore : IConfigStore
{
    public AppConfig Config { get; set; } = AppConfig.Default;

    public AppConfig RestoreConfig { get; set; } = AppConfig.Default;

    public AppConfig ResetConfig { get; set; } = AppConfig.Default;

    public Exception? LoadException { get; set; }

    public Exception? SaveException { get; set; }

    public Exception? RestoreException { get; set; }

    public Queue<Exception> RestoreFailures { get; } = new();

    public Exception? ResetException { get; set; }

    public int LoadCalls { get; private set; }

    public int RestoreCalls { get; private set; }

    public int ResetCalls { get; private set; }

    public List<AppConfig> Saves { get; } = [];

    public Task<AppConfig> LoadAsync(CancellationToken cancellationToken)
    {
        LoadCalls++;
        return LoadException is null
            ? Task.FromResult(Config)
            : Task.FromException<AppConfig>(LoadException);
    }

    public Task SaveAsync(AppConfig config, CancellationToken cancellationToken)
    {
        if (SaveException is not null)
        {
            return Task.FromException(SaveException);
        }

        Saves.Add(config);
        Config = config;
        return Task.CompletedTask;
    }

    public Task<AppConfig> RestoreBackupAsync(CancellationToken cancellationToken)
    {
        RestoreCalls++;
        var failure = RestoreException ??
            (RestoreFailures.Count > 0 ? RestoreFailures.Dequeue() : null);
        return failure is null
            ? Task.FromResult(RestoreConfig)
            : Task.FromException<AppConfig>(failure);
    }

    public Task<AppConfig> ResetAsync(CancellationToken cancellationToken)
    {
        ResetCalls++;
        return ResetException is null
            ? Task.FromResult(ResetConfig)
            : Task.FromException<AppConfig>(ResetException);
    }
}

internal sealed class FakeSingleInstanceGate : ISingleInstanceGate
{
    public bool IsPrimary { get; set; } = true;

    public bool Signaled { get; private set; }

    public int ListenerStarts { get; private set; }

    public bool Disposed { get; private set; }

    public bool TryAcquirePrimary() => IsPrimary;

    public void SignalActivation() => Signaled = true;

    public void StartActivationListener(Action onActivated, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(onActivated);
        ListenerStarts++;
    }

    public void Dispose() => Disposed = true;
}

internal sealed class FakeSettingsWindow : ISettingsWindowSurface
{
    public event EventHandler<System.ComponentModel.CancelEventArgs>? Closing;

    public object? DataContext { get; set; }

    public bool IsVisible { get; private set; }

    public int ShowCount { get; private set; }

    public int HideCount { get; private set; }

    public int ActivateCount { get; private set; }

    public List<SettingsPage> Navigations { get; } = [];

    public void Show()
    {
        ShowCount++;
        IsVisible = true;
    }

    public void Hide()
    {
        HideCount++;
        IsVisible = false;
    }

    public void Activate() => ActivateCount++;

    public void NavigateTo(SettingsPage page) => Navigations.Add(page);

    public bool RaiseClosing()
    {
        var args = new System.ComponentModel.CancelEventArgs();
        Closing?.Invoke(this, args);
        return args.Cancel;
    }
}

internal sealed class FakePromptView : IProxyPromptView
{
    public event EventHandler? Closed;

    public event Action<ProxyChoice>? ChoiceSelected;

    public ProxyPrompt? Prompt { get; private set; }

    public int ShowCount { get; private set; }

    public int CloseCount { get; private set; }

    public List<int> ShowThreadIds { get; } = [];

    public List<int> CloseThreadIds { get; } = [];

    public bool ClosedRaised { get; private set; }

    /// <summary>When true, ClosePrompt does not raise Closed until the test does.</summary>
    public bool DeferClosedEvent { get; set; }

    public void ShowPrompt(ProxyPrompt prompt)
    {
        Prompt = prompt;
        ShowCount++;
        ShowThreadIds.Add(Environment.CurrentManagedThreadId);
    }

    public void ClosePrompt()
    {
        CloseCount++;
        CloseThreadIds.Add(Environment.CurrentManagedThreadId);
        if (!DeferClosedEvent)
        {
            RaiseClosed();
        }
    }

    public void RaiseClosed()
    {
        if (ClosedRaised)
        {
            return;
        }

        ClosedRaised = true;
        Closed?.Invoke(this, EventArgs.Empty);
    }

    public void RaiseChoice(ProxyChoice choice) => ChoiceSelected?.Invoke(choice);

    public void RaiseUserClose() => ClosePrompt();
}

internal sealed class MutableClock
{
    public DateTimeOffset Now { get; set; } = new(2026, 10, 26, 0, 0, 0, TimeSpan.Zero);

    public DateTimeOffset Read() => Now;

    public void Advance(TimeSpan delta) => Now += delta;
}

/// <summary>
/// In-memory auto-start double. Substituting it for <c>AutoStartManager</c> is what
/// keeps the suite off the real <c>%APPDATA%\...\Startup</c> folder.
/// </summary>
internal sealed class RecordingAutoStartService : QuickProxy.App.Services.IAutoStartService
{
    public bool Enabled { get; set; }

    public Exception? EnableException { get; set; }

    public Exception? DisableException { get; set; }

    public int EnableCalls { get; private set; }

    public int DisableCalls { get; private set; }

    public int? LastDelaySeconds { get; private set; }

    public bool IsEnabled() => Enabled;

    public void Enable(string executablePath, int delaySeconds)
    {
        EnableCalls++;
        LastDelaySeconds = delaySeconds;
        if (EnableException is not null)
        {
            throw EnableException;
        }

        Enabled = true;
    }

    public void Disable()
    {
        DisableCalls++;
        if (DisableException is not null)
        {
            throw DisableException;
        }

        Enabled = false;
    }
}

/// <summary>
/// Test double for <see cref="IFileSystem"/>. Lets a test decide per path whether
/// the file "exists" so verify-path scenarios run without touching disk.
/// </summary>
internal sealed class StubFileSystem : IFileSystem
{
    private readonly HashSet<string> _existing = new(StringComparer.OrdinalIgnoreCase);

    public bool FileExists(string path) => _existing.Contains(path.Trim());

    public void AddExisting(params string[] paths)
    {
        foreach (var path in paths)
        {
            _existing.Add(path);
        }
    }
}
