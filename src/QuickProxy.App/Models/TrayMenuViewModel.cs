using QuickProxy.App.Properties;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Models;

public enum ProxyMenuState
{
    Unknown,
    Disabled,
    Enabled,
}

public enum TrayMenuEntryKind
{
    StatusHeader,
    Toggle,
    QuickPanel,
    CopyPowerShell,
    CopyCmd,
    CopyGitBash,
    LaunchCmd,
    Application,
    ManageApplications,
    Settings,
    AutoStart,
    Exit,
    Separator,
}

public sealed record TrayMenuEntry(TrayMenuEntryKind Kind, AppEntry? Application = null);

/// <summary>
/// Tray menu and tooltip presentation derived only from the last actual system
/// snapshot. A missing/failed snapshot is always "unknown", never "enabled".
/// </summary>
public sealed class TrayMenuViewModel
{
    public TrayMenuViewModel(AppConfig config, ProxySnapshot? snapshot, bool autoStartEnabled = false)
    {
        ArgumentNullException.ThrowIfNull(config);

        State = snapshot is null
            ? ProxyMenuState.Unknown
            : snapshot.Enabled
                ? ProxyMenuState.Enabled
                : ProxyMenuState.Disabled;

        ActualAddress = snapshot?.Server ?? string.Empty;
        HasAutoConfiguration = snapshot?.HasAutoConfiguration ?? false;
        AutoStartEnabled = autoStartEnabled;
        // Favorites are a top-level quick-launch list: sort them for predictable
        // access while keeping complete entries (including duplicate names).
        Applications = config.Applications
            .OrderBy(application => application.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(application => application.Name, StringComparer.Ordinal)
            .ToArray();

        StateText = State switch
        {
            ProxyMenuState.Enabled => Resources.ProxyStateEnabled,
            ProxyMenuState.Disabled => Resources.ProxyStateDisabled,
            _ => Resources.ProxyStateUnknown,
        };

        AddressText = State == ProxyMenuState.Unknown
            ? Resources.AddressTextUnknown
            : string.IsNullOrEmpty(ActualAddress)
                ? Resources.AddressTextEmpty
                : Resources.AddressText.Replace("{0}", ActualAddress, StringComparison.Ordinal);

        ToggleText = State switch
        {
            ProxyMenuState.Enabled => Resources.ToggleDisableProxy,
            ProxyMenuState.Disabled => Resources.ToggleEnableProxy,
            _ => Resources.ToggleRetryUnknown,
        };

        var addressPart = State == ProxyMenuState.Unknown
            ? Resources.AddressPartUnknown
            : string.IsNullOrEmpty(ActualAddress)
                ? Resources.AddressPartEmpty
                : Resources.AddressPartCurrent.Replace("{0}", ActualAddress, StringComparison.Ordinal);
        Tooltip = State == ProxyMenuState.Unknown
            ? Resources.TooltipUnknown
            : Resources.Tooltip.Replace("{0}", StateText, StringComparison.Ordinal).Replace("{1}", addressPart, StringComparison.Ordinal);
        if (HasAutoConfiguration)
        {
            Tooltip += Resources.TooltipAutoConfiguration;
        }

        Entries = BuildEntries();
    }

    public ProxyMenuState State { get; }

    public bool IsUnknown => State == ProxyMenuState.Unknown;

    public string StateText { get; }

    public string AddressText { get; }

    /// <summary>Disabled menu header with the actual state and address, not just tooltip.</summary>
    public string StatusHeaderText =>
        Resources.StatusHeaderFormat.Replace("{0}", StateText, StringComparison.Ordinal).Replace("{1}", AddressText, StringComparison.Ordinal);

    public string ToggleText { get; }

    public string Tooltip { get; }

    public bool HasAutoConfiguration { get; }

    /// <summary>
    /// The raw observed server string, or empty when the state is unknown. The
    /// panel shows this as a bare address under its headline, while the menu and
    /// tooltip use the labelled <see cref="AddressText"/> form.
    /// </summary>
    public string ActualServer => State == ProxyMenuState.Unknown ? string.Empty : ActualAddress;

    public bool AutoStartEnabled { get; }

    public IReadOnlyList<AppEntry> Applications { get; }

    public IReadOnlyList<TrayMenuEntry> Entries { get; }

    private string ActualAddress { get; }

    private List<TrayMenuEntry> BuildEntries()
    {
        // The redesign removed the duplicated entry point: "manage applications"
        // and "proxy settings" used to open the same window under two names, so
        // the right-click menu now carries a single Settings item. The full
        // application list lives in the quick panel instead.
        var entries = new List<TrayMenuEntry>
        {
            new(TrayMenuEntryKind.StatusHeader),
            new(TrayMenuEntryKind.Toggle),
            new(TrayMenuEntryKind.CopyPowerShell),
            new(TrayMenuEntryKind.CopyCmd),
            new(TrayMenuEntryKind.CopyGitBash),
            new(TrayMenuEntryKind.LaunchCmd),
            new(TrayMenuEntryKind.Separator),
        };

        foreach (var application in Applications)
        {
            entries.Add(new TrayMenuEntry(TrayMenuEntryKind.Application, application));
        }

        if (Applications.Count > 0)
        {
            entries.Add(new TrayMenuEntry(TrayMenuEntryKind.Separator));
        }

        // The two management entries used to be duplicates: both opened the same
        // monolithic settings window under different names. They are kept, because
        // the redesign's right-click menu still lists them, but each now targets a
        // distinct page, so the labels finally match what opens.
        entries.Add(new TrayMenuEntry(TrayMenuEntryKind.ManageApplications));
        entries.Add(new TrayMenuEntry(TrayMenuEntryKind.Settings));
        entries.Add(new TrayMenuEntry(TrayMenuEntryKind.AutoStart));
        entries.Add(new TrayMenuEntry(TrayMenuEntryKind.Exit));
        return entries;
    }
}
