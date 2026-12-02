using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Windows;
using QuickProxy.App.Models;
using QuickProxy.App.Properties;
using QuickProxy.App.Services;
using QuickProxy.Core.Configuration;
using QuickProxy.Core.Contracts;
using QuickProxy.Core.Proxy;

namespace QuickProxy.App.ViewModels;

/// <summary>
/// Settings/management editor for the redesigned five-page shell.
/// </summary>
/// <remarks>
/// <para>
/// The view model owns three independent concerns that must not be conflated:
/// the editable draft (what the user is typing), the saved configuration (the
/// last durable document), and the live system snapshot (what Windows actually
/// reports right now). The old single page merged all three, which is exactly
/// what the redesign calls out.
/// </para>
/// <para>
/// Saving writes the whole configuration through the shared store only after
/// validation, then lets the shell refresh the proxy state with the new
/// endpoint (which invalidates older confirmations).
/// </para>
/// </remarks>
public sealed class SettingsViewModel : INotifyPropertyChanged
{
    private readonly AppConfig _initialConfig;
    private readonly IConfigStore _store;
    private readonly Func<AppConfig, CancellationToken, Task> _onSaved;
    private readonly IUserNotifier _notifier;
    private readonly IFilePickerService? _filePicker;
    private readonly IAutoStartService _autoStartService;
    private readonly ISettingsShell? _shell;
    private readonly IFileSystem? _fileSystem;
    private readonly IApplicationIconProvider? _iconProvider;
    private readonly IProxyReachabilityProbe _reachabilityProbe;
    private readonly IShortcutResolver _shortcutResolver;
    private readonly IAppShortcutService _appShortcutService;

    private string _proxyAddress;
    private string? _language;
    private bool _autoStart;
    private int _autoStartDelay;
    private WindowThemePreference _theme;
    private AppEntryEditor? _selectedApplication;
    private bool? _desktopShortcutSucceeded;
    private bool? _startMenuShortcutSucceeded;
    private string? _errorMessage;
    private string? _successMessage;
    private bool _isSaving;
    private AppConfig _savedConfig;
    private ProxySnapshot? _systemSnapshot;
    private string _newBypassAddress = string.Empty;
    private bool _suppressDirty;
    private string _proxyProbeMessage = string.Empty;
    private bool _isProxyProbing;
    private bool _isProxyProbeSuccess;

    public SettingsViewModel(
        AppConfig config,
        IConfigStore store,
        Func<AppConfig, CancellationToken, Task> onSaved,
        IUserNotifier notifier,
        IFilePickerService? filePicker = null,
        IAutoStartService? autoStartService = null,
        ISettingsShell? shell = null,
        IFileSystem? fileSystem = null,
        IApplicationIconProvider? iconProvider = null,
        IProxyReachabilityProbe? reachabilityProbe = null,
        IShortcutResolver? shortcutResolver = null,
        IAppShortcutService? appShortcutService = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(onSaved);
        ArgumentNullException.ThrowIfNull(notifier);

        _initialConfig = config;
        _store = store;
        _onSaved = onSaved;
        _notifier = notifier;
        _filePicker = filePicker;
        _autoStartService = autoStartService ?? new AutoStartManager();
        _shell = shell;
        _fileSystem = fileSystem;
        // Icons are decorative, so a missing provider only costs the row its
        // picture; every row still falls back to its monogram.
        _iconProvider = iconProvider ?? new ExecutableIconProvider();
        _reachabilityProbe = reachabilityProbe ?? new TcpProxyReachabilityProbe();
        _shortcutResolver = shortcutResolver ?? new WindowsShortcutResolver();
        _appShortcutService = appShortcutService ?? new WindowsAppShortcutService();
        _proxyAddress = config.ProxyAddress;
        _language = config.Language;
        _theme = config.Theme;
        // Read the actual registration state: the tray toggle changes it directly
        // without going through the config store, so the JSON value may be stale.
        _autoStart = _autoStartService.IsEnabled() || config.AutoStart;
        _autoStartDelay = config.AutoStartDelay;
        _savedConfig = config;

        foreach (var application in config.Applications)
        {
            var editor = FromEntry(application, _fileSystem, _iconProvider);
            editor.PropertyChanged += OnApplicationEdited;
            Applications.Add(editor);
        }

        foreach (var host in SplitNoProxy(config.NoProxy))
        {
            BypassAddresses.Add(new NoProxyEntry(host));
        }

        // Existing configurations open ready to edit instead of showing a blank
        // editor whose row-dependent actions silently do nothing.
        SelectedApplication = Applications.Count > 0 ? Applications[0] : null;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    // ------------------------------------------------------------ draft state --

    public string ProxyAddress
    {
        get => _proxyAddress;
        set
        {
            if (SetField(ref _proxyAddress, value))
            {
                OnPropertyChanged(nameof(IsProxyAddressValid));
                OnPropertyChanged(nameof(ProxyAddressValidationMessage));
                OnPropertyChanged(nameof(HasProxyAddressError));
                OnPropertyChanged(nameof(IsDirty));
                // A previous probe result belongs to the old address.
                ClearProxyProbeResult();
            }
        }
    }

    /// <summary>Caption from the last TCP reachability probe, or empty.</summary>
    public string ProxyProbeMessage => _proxyProbeMessage;

    /// <summary>True while a TCP probe is in flight.</summary>
    public bool IsProxyProbing => _isProxyProbing;

    /// <summary>True when the last finished probe reported a successful connect.</summary>
    public bool IsProxyProbeSuccess => _isProxyProbeSuccess;

    /// <summary>True when the last finished probe reported failure or invalid input.</summary>
    public bool HasProxyProbeResult => _proxyProbeMessage.Length > 0;

    /// <summary>
    /// TCP-connects the current address. Format errors short-circuit without
    /// touching the network.
    /// </summary>
    public async Task ProbeProxyAsync(CancellationToken cancellationToken = default)
    {
        if (_isProxyProbing)
        {
            return;
        }

        if (!IsProxyAddressValid)
        {
            SetProxyProbeResult(Resources.ProxyProbeNeedValidAddress, success: false);
            return;
        }

        ProxyEndpoint endpoint;
        try
        {
            endpoint = ProxyEndpoint.Parse(_proxyAddress);
        }
        catch (FormatException)
        {
            SetProxyProbeResult(Resources.ProxyProbeNeedValidAddress, success: false);
            return;
        }

        _isProxyProbing = true;
        _proxyProbeMessage = Resources.ProxyProbeChecking;
        _isProxyProbeSuccess = false;
        OnPropertyChanged(nameof(IsProxyProbing));
        OnPropertyChanged(nameof(ProxyProbeMessage));
        OnPropertyChanged(nameof(IsProxyProbeSuccess));
        OnPropertyChanged(nameof(HasProxyProbeResult));

        try
        {
            var reachable = await _reachabilityProbe
                .CanConnectAsync(endpoint, cancellationToken)
                .ConfigureAwait(true);
            SetProxyProbeResult(
                reachable ? Resources.ProxyProbeReachable : Resources.ProxyProbeUnreachable,
                success: reachable);
        }
        catch (OperationCanceledException)
        {
            ClearProxyProbeResult();
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SocketException)
        {
            SetProxyProbeResult(Resources.ProxyProbeUnreachable, success: false);
        }
        finally
        {
            _isProxyProbing = false;
            OnPropertyChanged(nameof(IsProxyProbing));
        }
    }

    private void ClearProxyProbeResult()
    {
        if (_proxyProbeMessage.Length == 0 && !_isProxyProbeSuccess && !_isProxyProbing)
        {
            return;
        }

        _proxyProbeMessage = string.Empty;
        _isProxyProbeSuccess = false;
        _isProxyProbing = false;
        OnPropertyChanged(nameof(ProxyProbeMessage));
        OnPropertyChanged(nameof(IsProxyProbeSuccess));
        OnPropertyChanged(nameof(HasProxyProbeResult));
        OnPropertyChanged(nameof(IsProxyProbing));
    }

    private void SetProxyProbeResult(string message, bool success)
    {
        _proxyProbeMessage = message;
        _isProxyProbeSuccess = success;
        OnPropertyChanged(nameof(ProxyProbeMessage));
        OnPropertyChanged(nameof(IsProxyProbeSuccess));
        OnPropertyChanged(nameof(HasProxyProbeResult));
    }

    /// <summary>
    /// Field-level format check. This runs on every keystroke, so it must never
    /// throw; <see cref="ProxyEndpoint.Parse"/> is the single source of truth for
    /// what the saved configuration will accept.
    /// </summary>
    public bool IsProxyAddressValid
    {
        get
        {
            try
            {
                _ = ProxyEndpoint.Parse(_proxyAddress);
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
        }
    }

    /// <summary>Inline "valid / invalid" caption shown next to the address field.</summary>
    public string ProxyAddressValidationMessage =>
        IsProxyAddressValid ? Resources.ProxyAddressValidFormat : Resources.ProxyAddressInvalidFormat;

    /// <summary>
    /// The invalid address only escalates to an error colour once there is
    /// something to validate; an empty box is simply "not valid yet" and must not
    /// look like a failure on a freshly opened page.
    /// </summary>
    public bool HasProxyAddressError =>
        !string.IsNullOrWhiteSpace(_proxyAddress) && !IsProxyAddressValid;

    /// <summary>Removable bypass chips; the canonical text is rebuilt on save.</summary>
    public ObservableCollection<NoProxyEntry> BypassAddresses { get; } = [];

    /// <summary>Comma-separated form of <see cref="BypassAddresses"/>.</summary>
    public string NoProxy => string.Join(",", BypassAddresses.Select(entry => entry.Value).Where(value => value.Length > 0));

    public string NewBypassAddress
    {
        get => _newBypassAddress;
        set => SetField(ref _newBypassAddress, value);
    }

    public ObservableCollection<AppEntryEditor> Applications { get; } = [];

    public AppEntryEditor? SelectedApplication
    {
        get => _selectedApplication;
        set
        {
            // A ListBox clears SelectedItem synchronously while its selected
            // container is being removed, and its binding then pushes that null
            // back at us after the row is already gone. Ignoring the null while
            // rows still exist keeps the editor on a real row instead of
            // collapsing to an empty "nothing selected" state mid-edit.
            if (value is null && Applications.Count > 0)
            {
                return;
            }

            if (SetField(ref _selectedApplication, value))
            {
                OnPropertyChanged(nameof(HasSelection));
                ClearShortcutActionResults();
            }
        }
    }

    /// <summary>Drives row-dependent editor/actions so they never look usable when idle.</summary>
    public bool HasSelection => _selectedApplication is not null;

    /// <summary>Null until the user creates a Desktop shortcut; then true/false for button chrome.</summary>
    public bool? DesktopShortcutSucceeded
    {
        get => _desktopShortcutSucceeded;
        private set
        {
            if (SetField(ref _desktopShortcutSucceeded, value))
            {
                OnPropertyChanged(nameof(HasDesktopShortcutResult));
            }
        }
    }

    public bool HasDesktopShortcutResult => _desktopShortcutSucceeded.HasValue;

    /// <summary>Null until the user creates a Start Menu shortcut; then true/false for button chrome.</summary>
    public bool? StartMenuShortcutSucceeded
    {
        get => _startMenuShortcutSucceeded;
        private set
        {
            if (SetField(ref _startMenuShortcutSucceeded, value))
            {
                OnPropertyChanged(nameof(HasStartMenuShortcutResult));
            }
        }
    }

    public bool HasStartMenuShortcutResult => _startMenuShortcutSucceeded.HasValue;

    /// <summary>Whether the editor holds changes that are not in the saved document.</summary>
    public bool IsDirty => _suppressDirty || !DraftMatchesSaved();

    private readonly string _appVersion = ApplicationVersion.Current;

    /// <summary>Product version shown in the shell footer and Help page.</summary>
    public string AppVersion => _appVersion;

    /// <summary>Sidebar caption, e.g. <c>v1.0.0</c>.</summary>
    public string AppVersionCaption =>
        Resources.ShellVersionFormat.Replace("{0}", _appVersion, StringComparison.Ordinal);

    public string? ErrorMessage
    {
        get => _errorMessage;
        private set => SetField(ref _errorMessage, value);
    }

    public string? SuccessMessage
    {
        get => _successMessage;
        private set => SetField(ref _successMessage, value);
    }

    public bool HasError => !string.IsNullOrEmpty(_errorMessage);

    public bool HasSuccess => !string.IsNullOrEmpty(_successMessage);

    public bool IsSaving
    {
        get => _isSaving;
        private set
        {
            if (SetField(ref _isSaving, value))
            {
                OnPropertyChanged(nameof(CanSave));
            }
        }
    }

    /// <summary>True while a save is neither running nor blocked by a dirty check.</summary>
    public bool CanSave => !_isSaving;

    /// <summary>The last configuration successfully written (not the editor state).</summary>
    public AppConfig SavedConfig
    {
        get => _savedConfig;
        private set
        {
            if (SetField(ref _savedConfig, value))
            {
                OnPropertyChanged(nameof(SavedProxyAddress));
                OnPropertyChanged(nameof(IsDirty));
                NotifySystemViews();
            }
        }
    }

    /// <summary>Canonical saved address, shown in the read-only "saved" facts.</summary>
    public string SavedProxyAddress => _savedConfig.ProxyAddress;

    public string SavedNoProxy => _savedConfig.NoProxy;

    /// <summary>Bypass hosts as a single readable line for summary surfaces.</summary>
    public string SavedNoProxyDisplay => string.Join(" · ", SplitNoProxy(_savedConfig.NoProxy));

    public int SavedNoProxyCount => SplitNoProxy(_savedConfig.NoProxy).Count;

    /// <summary>Whether the saved configuration has no bypass entries at all.</summary>
    public bool SavedNoProxyIsEmpty => SavedNoProxyCount == 0;

    // -------------------------------------------------------- startup & look --

    /// <summary>Whether QuickProxy starts automatically when the user signs in.</summary>
    public bool AutoStart
    {
        get => _autoStart;
        set
        {
            if (SetField(ref _autoStart, value))
            {
                OnPropertyChanged(nameof(IsDirty));
                OnPropertyChanged(nameof(AutoStartSummaryText));
            }
        }
    }

    /// <summary>Seconds to wait before showing the tray icon after an automatic start.</summary>
    public int AutoStartDelay
    {
        get => _autoStartDelay;
        set
        {
            if (SetField(ref _autoStartDelay, value))
            {
                OnPropertyChanged(nameof(IsAutoStartDelayValid));
                OnPropertyChanged(nameof(AutoStartDelayValidationMessage));
                OnPropertyChanged(nameof(HasAutoStartDelayError));
                OnPropertyChanged(nameof(IsDirty));
                OnPropertyChanged(nameof(AutoStartDelaySummaryText));
            }
        }
    }

    /// <summary>
    /// The persisted range accepted by <see cref="AppConfig"/>. Values outside it
    /// used to be silently clamped to 10 on save, so the file disagreed with what
    /// the user typed and nothing said so. The editor now refuses them instead.
    /// </summary>
    public bool IsAutoStartDelayValid => _autoStartDelay is >= 0 and <= 300;

    public bool HasAutoStartDelayError => !IsAutoStartDelayValid;

    public string AutoStartDelayValidationMessage => IsAutoStartDelayValid
        ? string.Empty
        : Resources.StartupDelayInvalid;

    /// <summary>Saved theme preference; applied immediately and persisted on save.</summary>
    public WindowThemePreference Theme
    {
        get => _theme;
        set
        {
            if (SetField(ref _theme, value))
            {
                OnPropertyChanged(nameof(IsThemeSystem));
                OnPropertyChanged(nameof(IsThemeLight));
                OnPropertyChanged(nameof(IsThemeDark));
                OnPropertyChanged(nameof(ThemeSummaryText));
                OnPropertyChanged(nameof(IsDirty));
                _shell?.ApplyThemePreview(value);
            }
        }
    }

    public bool IsThemeSystem
    {
        get => _theme == WindowThemePreference.System;
        set => SetThemeFromCard(value, WindowThemePreference.System);
    }

    public bool IsThemeLight
    {
        get => _theme == WindowThemePreference.Light;
        set => SetThemeFromCard(value, WindowThemePreference.Light);
    }

    public bool IsThemeDark
    {
        get => _theme == WindowThemePreference.Dark;
        set => SetThemeFromCard(value, WindowThemePreference.Dark);
    }

    public string ThemeSummaryText => _theme switch
    {
        WindowThemePreference.Light => Resources.ThemeCardLight,
        WindowThemePreference.Dark => Resources.ThemeCardDark,
        _ => Resources.ThemeCardSystem,
    };

    public string AutoStartSummaryText => _autoStart ? Resources.StartupSummaryOn : Resources.StartupSummaryOff;

    public string AutoStartDelaySummaryText =>
        _autoStartDelay.ToString(CultureInfo.CurrentCulture) + " " + Resources.StartupDelayUnit;

    /// <summary>
    /// UI language code ("zh-CN", "en" or "ja"); <c>null</c> follows the system
    /// culture. A change only takes effect after a restart.
    /// </summary>
    public string? Language
    {
        get => _language;
        set
        {
            if (SetField(ref _language, NormalizeLanguage(value)))
            {
                OnPropertyChanged(nameof(IsLanguageChanged));
                OnPropertyChanged(nameof(LanguageIndex));
                OnPropertyChanged(nameof(ShowLanguageRestartHint));
                OnPropertyChanged(nameof(LanguageSummaryText));
                OnPropertyChanged(nameof(IsDirty));
            }
        }
    }

    /// <summary>
    /// Combo box position: 0 follows the system, then the shipped languages in
    /// <see cref="AppConfig.SupportedLanguages"/> order (zh-CN, en, ja).
    /// </summary>
    public int LanguageIndex
    {
        get => _language is null ? 0 : LanguagePosition(_language);
        set => Language = value <= 0
            ? null
            : AppConfig.SupportedLanguages[Math.Min(value, AppConfig.SupportedLanguages.Count) - 1];
    }

    /// <summary>
    /// Show the hint for a draft change or a saved choice that still differs
    /// from this session's initial language. Saving does not apply the language;
    /// the cached settings editor must retain the hint until the next process.
    /// </summary>
    public bool ShowLanguageRestartHint => IsLanguageChanged
        || !string.Equals(_savedConfig.Language, _initialConfig.Language, StringComparison.Ordinal);

    public string LanguageSummaryText => LanguageIndex switch
    {
        1 => Resources.LanguageChineseOption,
        2 => Resources.LanguageEnglishOption,
        3 => Resources.LanguageJapaneseOption,
        _ => Resources.LanguageSystemOption,
    };

    /// <summary>True when the editor language differs from the saved configuration.</summary>
    public bool IsLanguageChanged => !string.Equals(Language, _savedConfig.Language, StringComparison.Ordinal);

    // ------------------------------------------------------ system snapshot --

    /// <summary>
    /// The last actual system reading, or <c>null</c> when the read failed.
    /// <c>null</c> is a real state: every projection below must render it as
    /// unknown and never as enabled.
    /// </summary>
    public ProxySnapshot? SystemSnapshot
    {
        get => _systemSnapshot;
        private set
        {
            if (SetField(ref _systemSnapshot, value))
            {
                NotifySystemViews();
            }
        }
    }

    public bool IsSystemUnknown => _systemSnapshot is null;

    public bool IsSystemEnabled => _systemSnapshot?.Enabled == true;

    public bool IsSystemDisabled => _systemSnapshot is { Enabled: false };

    public bool HasAutoConfiguration => _systemSnapshot?.HasAutoConfiguration == true;

    /// <summary>Human-readable state, shared with the tray wording.</summary>
    public string SystemStateText => _systemSnapshot is null
        ? Resources.ProxyStateUnknown
        : _systemSnapshot.Enabled
            ? Resources.ProxyStateEnabled
            : Resources.ProxyStateDisabled;

    /// <summary>Actual address; never falls back to the saved one (that is the bug being fixed).</summary>
    public string SystemAddressText => _systemSnapshot is null
        ? Resources.AddressTextUnknown
        : string.IsNullOrEmpty(_systemSnapshot.Server)
            ? Resources.AddressTextEmpty
            : Resources.AddressText.Replace("{0}", _systemSnapshot.Server, StringComparison.Ordinal);

    /// <summary>
    /// The bare actual address for the status card, where the "address:" label
    /// would only duplicate the card's own layout. Unknown stays a word, because
    /// an empty line under a bold headline reads as a rendering bug.
    /// </summary>
    public string SystemAddressValue => _systemSnapshot is null
        ? Resources.PromptEmptyAddress
        : string.IsNullOrEmpty(_systemSnapshot.Server)
            ? Resources.ProxyEmptyAddressValue
            : _systemSnapshot.Server;

    /// <summary>State text for the status card headline, without the "system proxy" prefix.</summary>
    public string StatusHeadline => _systemSnapshot is null
        ? Resources.ProxyStateUnknown
        : _systemSnapshot.Enabled
            ? Resources.ProxyStateEnabled
            : Resources.ProxyStateDisabled;

    /// <summary>
    /// The single primary action's caption. It names the action ("turn it off"),
    /// not a generic "toggle", and it can never claim to disable something whose
    /// state is unknown: an unknown reading is retried, so the button says so.
    /// </summary>
    public string PrimaryActionText => _systemSnapshot is null
        ? Resources.ToggleRetryUnknownAction
        : _systemSnapshot.Enabled
            ? Resources.ToggleDisableProxy
            : Resources.ToggleEnableProxy;

    public string StatusBadgeText => _systemSnapshot is null
        ? Resources.OverviewBadgeUnknown
        : _systemSnapshot.Enabled
            ? Resources.OverviewBadgeHealthy
            : Resources.OverviewBadgeClosed;

    public string AutoConfigurationText => HasAutoConfiguration
        ? Resources.OverviewAutoConfigDetected
        : Resources.OverviewAutoConfigNotDetected;

    /// <summary>
    /// The proxy mode currently in force. Only manual HTTP is ever written by this
    /// tool, but an unknown read must not claim that mode is active.
    /// </summary>
    public string ProxyModeText => _systemSnapshot is null
        ? Resources.ProxyModeUnknownValue
        : Resources.ProxyModeManualValue;

    /// <summary>
    /// True when Windows has a proxy enabled at an address other than the saved
    /// one. The overview shows one actionable hint instead of a second form.
    /// </summary>
    public bool HasAddressMismatch =>
        _systemSnapshot is { Enabled: true } snapshot &&
        !string.IsNullOrEmpty(snapshot.Server) &&
        !ProxyServerComparer.AreEquivalent(snapshot.Server, _savedConfig.ProxyAddress);

    // ------------------------------------------------------------- commands --

    /// <summary>
    /// Applies a live snapshot pushed by the shell. Unknown stays unknown: a
    /// failed read is passed through as <c>null</c> rather than retained.
    /// </summary>
    public void UpdateSystemSnapshot(ProxySnapshot? snapshot) => SystemSnapshot = snapshot;

    /// <summary>Loads the freshest system state through the shell, if one is attached.</summary>
    public Task RefreshSystemStateAsync(CancellationToken cancellationToken = default) =>
        _shell?.RefreshProxyStateAsync(cancellationToken) ?? Task.CompletedTask;

    /// <summary>
    /// Runs the primary proxy action. This is the only path that changes the
    /// system proxy from the settings shell, and the shell owns the confirmation
    /// flow for address conflicts.
    /// </summary>
    public Task ToggleProxyAsync(CancellationToken cancellationToken = default) =>
        _shell?.ToggleProxyAsync(cancellationToken) ?? Task.CompletedTask;

    /// <summary>Copies a terminal proxy command for <paramref name="shellKind"/>.</summary>
    public Task CopyCommandAsync(ShellKind shellKind) =>
        _shell?.CopyCommandAsync(shellKind) ?? Task.CompletedTask;

    /// <summary>Launches a saved application with the proxy environment injected.</summary>
    public Task LaunchApplicationAsync(AppEntry entry) =>
        _shell?.LaunchApplicationAsync(entry) ?? Task.CompletedTask;

    /// <summary>Persists the in-memory system snapshot raised by the shell.</summary>
    public void OnSystemSnapshotChanged(ProxySnapshot snapshot) => SystemSnapshot = snapshot;

    /// <summary>Marks the system state unknown after a failed read.</summary>
    public void OnSystemReadFailed() => SystemSnapshot = null;

    public void AddApplication()
    {
        var editor = new AppEntryEditor(Guid.NewGuid(), _fileSystem, _iconProvider);
        editor.PropertyChanged += OnApplicationEdited;
        Applications.Add(editor);
        SelectedApplication = editor;
        NotifyDirty();
    }

    /// <summary>
    /// Turns dropped files into configured rows. Only direct-launch executables
    /// qualify, and a path already in the list is not added twice.
    /// </summary>
    /// <remarks>
    /// The drop gesture is the shortest path from "I have this program" to
    /// "QuickProxy can launch it", so everything the file itself can tell us
    /// (display name, executable, working directory) is filled in here rather
    /// than making the user retype it. Path handling stays in the ViewModel so
    /// the view only reports what was dropped.
    /// </remarks>
    /// <returns>How many rows were added.</returns>
    public int AddDroppedExecutables(IEnumerable<string?> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var existing = Applications
            .Select(application => application.ExecutablePath)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var added = 0;
        var ignored = 0;
        var duplicates = 0;

        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path) ||
                !_shortcutResolver.TryResolve(path, out var resolved))
            {
                ignored++;
                continue;
            }

            var normalized = resolved.ExecutablePath.Trim();
            if (!existing.Add(normalized))
            {
                duplicates++;
                continue;
            }

            var editor = new AppEntryEditor(Guid.NewGuid(), _fileSystem, _iconProvider)
            {
                Name = resolved.DisplayName,
                ExecutablePath = normalized,
                WorkingDirectory = resolved.WorkingDirectory ?? Path.GetDirectoryName(normalized),
                Arguments = resolved.Arguments,
            };
            editor.PropertyChanged += OnApplicationEdited;
            Applications.Add(editor);
            SelectedApplication = editor;
            added++;
        }

        if (added > 0)
        {
            NotifyDirty();
        }

        // Report the first reason the user would otherwise be confused by, but
        // never claim success when nothing was added.
        ErrorMessage = ignored > 0
            ? Resources.ApplicationsDropIgnored
            : duplicates > 0
                ? Resources.ApplicationsDropDuplicate
                : null;

        return added;
    }

    public bool DeleteSelected()
    {
        if (SelectedApplication is not { } selected)
        {
            return false;
        }

        var index = Applications.IndexOf(selected);
        if (index < 0)
        {
            return false;
        }

        selected.PropertyChanged -= OnApplicationEdited;
        Applications.RemoveAt(index);
        SelectedApplication = Applications.Count == 0
            ? null
            : Applications[Math.Min(index, Applications.Count - 1)];
        NotifyDirty();
        return true;
    }

    /// <summary>Removes a specific row (the list's inline "remove" action).</summary>
    public bool RemoveApplication(AppEntryEditor editor)
    {
        ArgumentNullException.ThrowIfNull(editor);

        var index = Applications.IndexOf(editor);
        if (index < 0)
        {
            return false;
        }

        editor.PropertyChanged -= OnApplicationEdited;
        Applications.RemoveAt(index);
        if (ReferenceEquals(SelectedApplication, editor))
        {
            SelectedApplication = Applications.Count == 0
                ? null
                : Applications[Math.Min(index, Applications.Count - 1)];
        }

        NotifyDirty();
        return true;
    }

    public bool MoveSelectedUp()
    {
        if (SelectedApplication is not { } selected)
        {
            return false;
        }

        var index = Applications.IndexOf(selected);
        if (index <= 0)
        {
            return false;
        }

        Applications.Move(index, index - 1);
        NotifyDirty();
        return true;
    }

    public bool MoveSelectedDown()
    {
        if (SelectedApplication is not { } selected)
        {
            return false;
        }

        var index = Applications.IndexOf(selected);
        if (index < 0 || index >= Applications.Count - 1)
        {
            return false;
        }

        Applications.Move(index, index + 1);
        NotifyDirty();
        return true;
    }

    /// <summary>Adds a bypass chip from <see cref="NewBypassAddress"/>.</summary>
    public bool AddBypassAddress()
    {
        var candidate = NewBypassAddress.Trim();

        // A pasted comma-separated list is accepted as well; the chip editor must
        // not force the user to understand the delimiter.
        var parts = SplitNoProxy(candidate);
        if (parts.Count == 0)
        {
            return false;
        }

        var added = false;
        foreach (var part in parts)
        {
            if (BypassAddresses.Any(entry => string.Equals(entry.Value, part, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            BypassAddresses.Add(new NoProxyEntry(part));
            added = true;
        }

        NewBypassAddress = string.Empty;
        if (added)
        {
            NotifyBypassChanged();
        }

        return added;
    }

    public bool RemoveBypassAddress(NoProxyEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (!BypassAddresses.Remove(entry))
        {
            return false;
        }

        NotifyBypassChanged();
        return true;
    }

    public bool MoveBypassUp(NoProxyEntry entry)
    {
        var index = BypassAddresses.IndexOf(entry);
        if (index <= 0)
        {
            return false;
        }

        BypassAddresses.Move(index, index - 1);
        NotifyBypassChanged();
        return true;
    }

    public bool MoveBypassDown(NoProxyEntry entry)
    {
        var index = BypassAddresses.IndexOf(entry);
        if (index < 0 || index >= BypassAddresses.Count - 1)
        {
            return false;
        }

        BypassAddresses.Move(index, index + 1);
        NotifyBypassChanged();
        return true;
    }

    /// <summary>Verifies the selected row's executable on disk.</summary>
    public void VerifySelectedExecutable() => SelectedApplication?.VerifyExecutable();

    /// <summary>Creates a Desktop shortcut that relaunches this app through QuickProxy.</summary>
    public bool CreateDesktopShortcut() => CreateShortcut(AppShortcutLocation.Desktop);

    /// <summary>Creates a Start Menu shortcut under Programs\QuickProxy.</summary>
    public bool CreateStartMenuShortcut() => CreateShortcut(AppShortcutLocation.StartMenu);

    private bool CreateShortcut(AppShortcutLocation location)
    {
        if (SelectedApplication is not { } selected || !selected.IsConfigured)
        {
            ErrorMessage = Resources.SelectApplicationFirstExecutable;
            SuccessMessage = null;
            SetShortcutResult(location, succeeded: false);
            return false;
        }

        try
        {
            var path = _appShortcutService.Create(selected.ToEntry(), location);
            ErrorMessage = null;
            SuccessMessage = Resources.ApplicationsShortcutCreated.Replace("{0}", path, StringComparison.Ordinal);
            SetShortcutResult(location, succeeded: true);
            return true;
        }
        catch (Exception exception)
        {
            SuccessMessage = null;
            ErrorMessage = Resources.ApplicationsShortcutFailed.Replace("{0}", exception.Message, StringComparison.Ordinal);
            SetShortcutResult(location, succeeded: false);
            return false;
        }
    }

    private void SetShortcutResult(AppShortcutLocation location, bool succeeded)
    {
        if (location == AppShortcutLocation.Desktop)
        {
            DesktopShortcutSucceeded = succeeded;
        }
        else
        {
            StartMenuShortcutSucceeded = succeeded;
        }
    }

    private void ClearShortcutActionResults()
    {
        DesktopShortcutSucceeded = null;
        StartMenuShortcutSucceeded = null;
    }

    /// <summary>
    /// Restores the editor to the saved document. Language and theme are part of
    /// the draft, so reverting must reset them too, not just the text fields.
    /// </summary>
    public void RevertChanges()
    {
        _suppressDirty = true;
        try
        {
            ProxyAddress = _savedConfig.ProxyAddress;
            Language = _savedConfig.Language;
            Theme = _savedConfig.Theme;
            AutoStart = _savedConfig.AutoStart;
            AutoStartDelay = _savedConfig.AutoStartDelay;

            foreach (var entry in Applications)
            {
                entry.PropertyChanged -= OnApplicationEdited;
            }

            Applications.Clear();
            foreach (var application in _savedConfig.Applications)
            {
                // Same wiring as the initial load: omit the icon provider and
                // reverted rows silently fall back to monograms forever.
                var editor = FromEntry(application, _fileSystem, _iconProvider);
                editor.PropertyChanged += OnApplicationEdited;
                Applications.Add(editor);
            }

            BypassAddresses.Clear();
            foreach (var host in SplitNoProxy(_savedConfig.NoProxy))
            {
                BypassAddresses.Add(new NoProxyEntry(host));
            }

            SelectedApplication = Applications.Count > 0 ? Applications[0] : null;
            NewBypassAddress = string.Empty;
            ErrorMessage = null;
            SuccessMessage = null;
        }
        finally
        {
            _suppressDirty = false;
        }

        NotifyDirty();
        OnPropertyChanged(nameof(NoProxy));
        OnPropertyChanged(nameof(IsLanguageChanged));
        OnPropertyChanged(nameof(ShowLanguageRestartHint));
    }

    public void BrowseExecutable(Window? owner = null)
    {
        if (SelectedApplication is not { } selected)
        {
            ErrorMessage = Resources.SelectApplicationFirstExecutable;
            return;
        }

        if (_filePicker is null)
        {
            ErrorMessage = Resources.ExecutablePickerUnavailable;
            return;
        }

        ErrorMessage = null;
        try
        {
            var picked = _filePicker.PickExecutable(
                string.IsNullOrWhiteSpace(selected.ExecutablePath) ? null : selected.ExecutablePath,
                owner);
            if (string.IsNullOrWhiteSpace(picked))
            {
                return;
            }

            if (!_shortcutResolver.TryResolve(picked, out var resolved))
            {
                ErrorMessage = Resources.ApplicationsDropIgnored;
                return;
            }

            selected.ExecutablePath = resolved.ExecutablePath;
            if (string.IsNullOrWhiteSpace(selected.Name) ||
                string.Equals(selected.Name, Resources.UnnamedApplication, StringComparison.Ordinal))
            {
                selected.Name = resolved.DisplayName;
            }

            if (string.IsNullOrWhiteSpace(selected.WorkingDirectory))
            {
                selected.WorkingDirectory = resolved.WorkingDirectory;
            }

            if (string.IsNullOrWhiteSpace(selected.Arguments) &&
                !string.IsNullOrWhiteSpace(resolved.Arguments))
            {
                selected.Arguments = resolved.Arguments;
            }

            selected.ClearVerification();
        }
        catch (Exception exception)
        {
            ErrorMessage = Resources.ExecutablePickerFailed.Replace("{0}", exception.Message, StringComparison.Ordinal);
        }
    }

    public void BrowseWorkingDirectory(Window? owner = null)
    {
        if (SelectedApplication is not { } selected)
        {
            ErrorMessage = Resources.SelectApplicationFirstDirectory;
            return;
        }

        if (_filePicker is null)
        {
            ErrorMessage = Resources.DirectoryPickerUnavailable;
            return;
        }

        ErrorMessage = null;
        try
        {
            var picked = _filePicker.PickFolder(
                string.IsNullOrWhiteSpace(selected.WorkingDirectory) ? null : selected.WorkingDirectory,
                owner);
            if (!string.IsNullOrWhiteSpace(picked))
            {
                selected.WorkingDirectory = picked;
            }
        }
        catch (Exception exception)
        {
            ErrorMessage = Resources.DirectoryPickerFailed.Replace("{0}", exception.Message, StringComparison.Ordinal);
        }
    }

    public async Task<bool> SaveAsync(CancellationToken cancellationToken)
    {
        if (IsSaving)
        {
            return false;
        }

        ErrorMessage = null;
        SuccessMessage = null;

        if (!TryBuildConfiguration(out var configuration, out var validationError))
        {
            ErrorMessage = validationError;
            return false;
        }

        IsSaving = true;
        try
        {
            try
            {
                await _store.SaveAsync(configuration, cancellationToken).ConfigureAwait(true);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                ErrorMessage = Resources.SaveCancelled;
                return false;
            }
            catch (ConfigurationException exception)
            {
                ErrorMessage = Resources.SaveFailed.Replace("{0}", exception.Message, StringComparison.Ordinal);
                return false;
            }
            catch (Exception exception)
            {
                ErrorMessage = Resources.SaveFailed.Replace("{0}", exception.Message, StringComparison.Ordinal);
                return false;
            }

            // The file is durable at this point; a refresh failure below is not a
            // save failure, but the editor baseline now reflects the saved document.
            var languageChanged = IsLanguageChanged;
            SavedConfig = configuration;
            ProxyAddress = configuration.ProxyAddress;
            Language = configuration.Language;
            AutoStart = configuration.AutoStart;
            AutoStartDelay = configuration.AutoStartDelay;
            Theme = configuration.Theme;
            OnPropertyChanged(nameof(NoProxy));
            OnPropertyChanged(nameof(IsLanguageChanged));
            OnPropertyChanged(nameof(ShowLanguageRestartHint));

            // Keep the startup registration in sync with the saved preference.
            try
            {
                if (configuration.AutoStart)
                {
                    _autoStartService.Enable(
                        Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "QuickProxy.App.exe"),
                        configuration.AutoStartDelay);
                }
                else
                {
                    _autoStartService.Disable();
                }
            }
            catch (Exception exception)
            {
                SuccessMessage = Resources.AutoStartError.Replace("{0}", exception.Message, StringComparison.Ordinal);
                OnPropertyChanged(nameof(HasSuccess));
                _notifier.ShowWarning(SuccessMessage);
                NotifyDirty();
                return true;
            }

            try
            {
                await _onSaved(configuration, cancellationToken).ConfigureAwait(true);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                ErrorMessage = Resources.SavedButRefreshCancelled;
                return true;
            }
            catch (Exception exception)
            {
                SuccessMessage = Resources.SavedButRefreshFailed.Replace("{0}", exception.Message, StringComparison.Ordinal);
                OnPropertyChanged(nameof(HasSuccess));
                _notifier.ShowWarning(SuccessMessage);
                NotifyDirty();
                return true;
            }

            SuccessMessage = languageChanged
                ? $"{Resources.SaveSucceeded}{Resources.SavedLanguageRestartRequired}"
                : Resources.SaveSucceeded;
            OnPropertyChanged(nameof(HasSuccess));
            NotifyDirty();
            return true;
        }
        finally
        {
            IsSaving = false;
        }
    }

    private bool TryBuildConfiguration(out AppConfig configuration, out string? error)
    {
        configuration = _initialConfig;
        error = null;

        ProxyEndpoint endpoint;
        try
        {
            endpoint = ProxyEndpoint.Parse(ProxyAddress);
        }
        catch (FormatException exception)
        {
            error = Resources.InvalidProxyAddress.Replace("{0}", exception.Message, StringComparison.Ordinal);
            return false;
        }

        if (!string.IsNullOrWhiteSpace(ProxyAddress) && !IsProxyAddressValid)
        {
            error = Resources.InvalidProxyAddress.Replace("{0}", _proxyAddress, StringComparison.Ordinal);
            return false;
        }

        if (!IsAutoStartDelayValid)
        {
            error = Resources.StartupDelayInvalid;
            return false;
        }

        var entries = new List<AppEntry>(Applications.Count);
        for (var index = 0; index < Applications.Count; index++)
        {
            var editor = Applications[index];
            var displayName = string.IsNullOrWhiteSpace(editor.Name)
                ? Resources.ApplicationNumber.Replace("{0}", (index + 1).ToString(CultureInfo.CurrentCulture), StringComparison.Ordinal)
                : $"“{editor.Name.Trim()}”";

            if (string.IsNullOrWhiteSpace(editor.Name))
            {
                error = Resources.ApplicationNameRequired.Replace("{0}", (index + 1).ToString(CultureInfo.CurrentCulture), StringComparison.Ordinal);
                return false;
            }

            if (string.IsNullOrWhiteSpace(editor.ExecutablePath))
            {
                error = Resources.ExecutableRequired.Replace("{0}", displayName, StringComparison.Ordinal);
                return false;
            }

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(editor.ExecutablePath.Trim());
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                error = Resources.ExecutablePathInvalid.Replace("{0}", displayName, StringComparison.Ordinal).Replace("{1}", exception.Message, StringComparison.Ordinal);
                return false;
            }

            if (!string.Equals(Path.GetExtension(fullPath), ".exe", StringComparison.OrdinalIgnoreCase))
            {
                error = Resources.ExecutableMustBeExe.Replace("{0}", displayName, StringComparison.Ordinal);
                return false;
            }

            entries.Add(editor.ToEntry());
        }

        configuration = new AppConfig(
            _initialConfig.SchemaVersion,
            endpoint.HttpUri,
            entries,
            NoProxy,
            Language,
            AutoStart,
            AutoStartDelay,
            Theme);
        return true;
    }

    /// <summary>Guards the combo box binding: anything outside the shipped set means follow-system.</summary>
    internal static string? NormalizeLanguage(string? language) =>
        language is null || AppConfig.SupportedLanguages.Contains(language, StringComparer.Ordinal)
            ? language
            : null;

    private static int LanguagePosition(string language)
    {
        for (var index = 0; index < AppConfig.SupportedLanguages.Count; index++)
        {
            if (string.Equals(AppConfig.SupportedLanguages[index], language, StringComparison.Ordinal))
            {
                return index + 1;
            }
        }

        return 0;
    }

    /// <summary>
    /// Splits the stored comma-separated bypass value into trimmed, de-duplicated
    /// hosts. An empty value yields an empty list, which the page renders as an
    /// explicit "everything goes through the proxy" note rather than a blank box.
    /// </summary>
    internal static IReadOnlyList<string> SplitNoProxy(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (seen.Add(part))
            {
                result.Add(part);
            }
        }

        return result;
    }

    private static AppEntryEditor FromEntry(
        AppEntry entry,
        IFileSystem? fileSystem = null,
        IApplicationIconProvider? iconProvider = null) =>
        new(entry.Id, fileSystem, iconProvider)
        {
            Name = entry.Name,
            ExecutablePath = entry.ExecutablePath,
            Arguments = entry.Arguments,
            WorkingDirectory = entry.WorkingDirectory,
            InjectProxyServer = entry.InjectProxyServer,
        };

    private void SetThemeFromCard(bool isChecked, WindowThemePreference preference)
    {
        // Three radio buttons bind to three independent bools; only the checked
        // transition may write, otherwise unchecking one card would clobber the
        // selection the user just made.
        if (isChecked && _theme != preference)
        {
            Theme = preference;
        }
    }

    private void NotifyBypassChanged()
    {
        OnPropertyChanged(nameof(NoProxy));
        OnPropertyChanged(nameof(IsDirty));
    }

    private void NotifySystemViews()
    {
        OnPropertyChanged(nameof(IsSystemUnknown));
        OnPropertyChanged(nameof(IsSystemEnabled));
        OnPropertyChanged(nameof(IsSystemDisabled));
        OnPropertyChanged(nameof(HasAutoConfiguration));
        OnPropertyChanged(nameof(SystemStateText));
        OnPropertyChanged(nameof(SystemAddressText));
        OnPropertyChanged(nameof(SystemAddressValue));
        OnPropertyChanged(nameof(ProxyModeText));
        OnPropertyChanged(nameof(StatusHeadline));
        OnPropertyChanged(nameof(PrimaryActionText));
        OnPropertyChanged(nameof(StatusBadgeText));
        OnPropertyChanged(nameof(AutoConfigurationText));
        OnPropertyChanged(nameof(HasAddressMismatch));
    }

    private void OnApplicationEdited(object? sender, PropertyChangedEventArgs e) => NotifyDirty();

    private void NotifyDirty() => OnPropertyChanged(nameof(IsDirty));

    /// <summary>
    /// Structural comparison of the draft against the saved document. Comparing
    /// rendered text would make whitespace-only edits look dirty; comparing the
    /// built document would raise validation errors mid-typing. This walks the
    /// modelled values instead.
    /// </summary>
    private bool DraftMatchesSaved()
    {
        if (!string.Equals(_proxyAddress, _savedConfig.ProxyAddress, StringComparison.Ordinal) &&
            !ProxyServerComparer.AreEquivalent(_proxyAddress, _savedConfig.ProxyAddress))
        {
            return false;
        }

        if (!string.Equals(NormalizeNoProxyForCompare(NoProxy), NormalizeNoProxyForCompare(_savedConfig.NoProxy), StringComparison.Ordinal))
        {
            return false;
        }

        if (!string.Equals(_language, _savedConfig.Language, StringComparison.Ordinal) ||
            _autoStart != _savedConfig.AutoStart ||
            _autoStartDelay != _savedConfig.AutoStartDelay ||
            _theme != _savedConfig.Theme)
        {
            return false;
        }

        if (Applications.Count != _savedConfig.Applications.Count)
        {
            return false;
        }

        for (var index = 0; index < Applications.Count; index++)
        {
            var draft = Applications[index].ToEntry();
            var saved = _savedConfig.Applications[index];
            if (draft.Id != saved.Id ||
                !string.Equals(draft.Name, saved.Name, StringComparison.Ordinal) ||
                !string.Equals(draft.ExecutablePath, saved.ExecutablePath, StringComparison.Ordinal) ||
                !string.Equals(draft.Arguments, saved.Arguments, StringComparison.Ordinal) ||
                !string.Equals(draft.WorkingDirectory, saved.WorkingDirectory, StringComparison.Ordinal) ||
                draft.InjectProxyServer != saved.InjectProxyServer)
            {
                return false;
            }
        }

        return true;
    }

    private static string NormalizeNoProxyForCompare(string? value) =>
        string.Join(",", SplitNoProxy(value).OrderBy(host => host, StringComparer.OrdinalIgnoreCase));

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged(string? propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
