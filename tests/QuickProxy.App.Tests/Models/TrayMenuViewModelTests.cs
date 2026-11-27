using QuickProxy.App.Models;
using QuickProxy.App.Properties;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Tests.Models;

public sealed class TrayMenuViewModelTests
{
    [Fact]
    public void TopLevelApplicationsAreSortedWithoutLosingSavedEntries()
    {
        var config = ConfigWith("Zulu", "alpha", "Beta");
        var menu = new TrayMenuViewModel(
            config,
            new ProxySnapshot(false, "127.0.0.1:7890", false));

        Assert.Equal(
            ["alpha", "Beta", "Zulu"],
            menu.Applications.Select(application => application.Name));

        var applicationEntries = menu.Entries
            .Where(entry => entry.Kind == TrayMenuEntryKind.Application)
            .Select(entry => entry.Application!.Name);
        Assert.Equal(["alpha", "Beta", "Zulu"], applicationEntries);
    }

    [Fact]
    public void DisabledProxyOffersEnableAndKeepsActualAddress()
    {
        var menu = new TrayMenuViewModel(
            AppConfig.Default,
            new ProxySnapshot(false, "external.example:8080", false));

        Assert.Equal(ProxyMenuState.Disabled, menu.State);
        Assert.Equal(Resources.ToggleEnableProxy, menu.ToggleText);
        Assert.Contains("external.example:8080", menu.AddressText, StringComparison.Ordinal);
        Assert.Contains("external.example:8080", menu.Tooltip, StringComparison.Ordinal);
    }

    [Fact]
    public void EnabledProxyShowsActualAddressAndDisableAction()
    {
        var menu = new TrayMenuViewModel(
            AppConfig.Default,
            new ProxySnapshot(true, "external.example:8080", false));

        Assert.Equal(ProxyMenuState.Enabled, menu.State);
        Assert.Equal(Resources.ToggleDisableProxy, menu.ToggleText);
        Assert.Contains("external.example:8080", menu.Tooltip, StringComparison.Ordinal);
        Assert.DoesNotContain("127.0.0.1", menu.Tooltip, StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownStatusNeverPresentsEnabled()
    {
        var menu = new TrayMenuViewModel(AppConfig.Default, snapshot: null);

        Assert.Equal(ProxyMenuState.Unknown, menu.State);
        Assert.True(menu.IsUnknown);
        Assert.Equal(Resources.ProxyStateUnknown, menu.StateText);
        Assert.Equal(Resources.ToggleRetryUnknown, menu.ToggleText);
        Assert.Equal(Resources.TooltipUnknown, menu.Tooltip);
    }

    [Fact]
    public void MenuStartsWithDisabledStatusHeaderShowingActualAddress()
    {
        var menu = new TrayMenuViewModel(
            AppConfig.Default,
            new ProxySnapshot(false, "external.example:8080", false));

        var header = menu.Entries[0];
        Assert.Equal(TrayMenuEntryKind.StatusHeader, header.Kind);
        Assert.Contains(Resources.ProxyStateDisabled, menu.StatusHeaderText, StringComparison.Ordinal);
        Assert.Contains("external.example:8080", menu.StatusHeaderText, StringComparison.Ordinal);
    }

    [Fact]
    public void StatusHeaderReflectsUnknownOnReadFailure()
    {
        var menu = new TrayMenuViewModel(AppConfig.Default, snapshot: null);

        var header = menu.Entries[0];
        Assert.Equal(TrayMenuEntryKind.StatusHeader, header.Kind);
        Assert.Contains(Resources.ProxyStateUnknown, menu.StatusHeaderText, StringComparison.Ordinal);
        Assert.DoesNotContain(Resources.ProxyStateEnabled, menu.StatusHeaderText, StringComparison.Ordinal);
    }

    [Fact]
    public void MenuPutsApplicationsBeforeManagementActions()
    {
        var menu = new TrayMenuViewModel(
            ConfigWith("A", "B"),
            new ProxySnapshot(true, "127.0.0.1:7890", false));

        Assert.Equal(TrayMenuEntryKind.StatusHeader, menu.Entries[0].Kind);
        Assert.Equal(TrayMenuEntryKind.Toggle, menu.Entries[1].Kind);
        Assert.Equal(TrayMenuEntryKind.CopyPowerShell, menu.Entries[2].Kind);
        Assert.Equal(TrayMenuEntryKind.CopyCmd, menu.Entries[3].Kind);
        Assert.Equal(TrayMenuEntryKind.CopyGitBash, menu.Entries[4].Kind);
        Assert.Equal(TrayMenuEntryKind.LaunchCmd, menu.Entries[5].Kind);

        var lastApplication = menu.Entries
            .Select((entry, index) => (entry, index))
            .Where(pair => pair.entry.Kind == TrayMenuEntryKind.Application)
            .Max(pair => pair.index);
        var manage = menu.Entries
            .Select((entry, index) => (entry, index))
            .Single(pair => pair.entry.Kind == TrayMenuEntryKind.ManageApplications)
            .index;

        Assert.True(lastApplication < manage);
        Assert.Equal(TrayMenuEntryKind.Settings, menu.Entries[^3].Kind);
        Assert.Equal(TrayMenuEntryKind.AutoStart, menu.Entries[^2].Kind);
        Assert.Equal(TrayMenuEntryKind.Exit, menu.Entries[^1].Kind);
    }

    [Fact]
    public void ManagementEntriesAreNoLongerDuplicatesOfOneAnother()
    {
        // The redesign's P1 finding: "manage applications" and "proxy settings"
        // both opened the same window. They must stay distinct destinations.
        var menu = new TrayMenuViewModel(AppConfig.Default, new ProxySnapshot(false, "127.0.0.1:7890", false));

        var managementKinds = menu.Entries
            .Select(entry => entry.Kind)
            .Where(kind => kind is TrayMenuEntryKind.ManageApplications or TrayMenuEntryKind.Settings)
            .ToArray();

        Assert.Equal([TrayMenuEntryKind.ManageApplications, TrayMenuEntryKind.Settings], managementKinds);
    }

    [Fact]
    public void AutoConfigurationIsExposedAsWarning()
    {
        var menu = new TrayMenuViewModel(
            AppConfig.Default,
            new ProxySnapshot(true, "127.0.0.1:7890", HasAutoConfiguration: true));

        Assert.True(menu.HasAutoConfiguration);
    }

    private static AppConfig ConfigWith(params string[] names) =>
        new(
            1,
            "http://127.0.0.1:7890",
            names.Select((name, index) => new AppEntry(
                Guid.NewGuid(),
                name,
                $"C:\\Apps\\{name}.exe",
                string.Empty,
                null)).ToArray());
}
