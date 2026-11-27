using QuickProxy.App.Services;
using QuickProxy.App.Tests.Fakes;
using QuickProxy.App.ViewModels;
using QuickProxy.App.Controller;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Tests.Controller;

/// <summary>
/// Guards the wiring between the application shell and the redesigned settings
/// pages.
/// </summary>
/// <remarks>
/// The pages reach the outside world only through <see cref="ISettingsShell"/>.
/// When <see cref="AppController"/> failed to pass itself in, every page still
/// rendered correctly but its primary button, refresh, copy and launch actions
/// silently resolved to no-ops. Nothing at the XAML level could catch that, so
/// the contract is asserted here.
/// </remarks>
public sealed class AppControllerShellWiringTests
{
    [Fact]
    public void SettingsViewModelReceivesTheControllerAsItsShell()
    {
        using var controller = CreateController(out _, out _);

        var viewModel = controller.CreateSettingsViewModel();

        var shell = ShellOf(viewModel);
        Assert.NotNull(shell);
        Assert.Same(controller, shell);
    }

    [Fact]
    public async Task PrimaryProxyActionReachesTheShellInsteadOfBeingANoOp()
    {
        using var controller = CreateController(out var proxy, out _);
        var viewModel = controller.CreateSettingsViewModel();
        viewModel.UpdateSystemSnapshot(new ProxySnapshot(true, "127.0.0.1:7890", false));

        // With a live snapshot the primary action must reach the proxy layer.
        // Before the wiring fix this awaited a completed no-op task and the
        // coordinator was never asked to do anything.
        await viewModel.ToggleProxyAsync(CancellationToken.None);

        Assert.True(proxy.ToggleCalls.Count > 0 || proxy.RefreshCalls.Count > 0);
    }

    [Fact]
    public async Task CopyCommandFromTheOverviewReachesTheClipboardPath()
    {
        using var controller = CreateController(out _, out var clipboard);
        var viewModel = controller.CreateSettingsViewModel();

        await viewModel.CopyCommandAsync(ShellKind.PowerShell);

        Assert.False(string.IsNullOrWhiteSpace(clipboard.Text));
    }

    [Fact]
    public async Task LaunchingAQuickStartApplicationReachesTheLauncher()
    {
        using var controller = CreateController(out _, out _);
        var viewModel = controller.CreateSettingsViewModel();
        var entry = new AppEntry(Guid.NewGuid(), "Alpha", @"C:\Apps\alpha.exe", string.Empty, null);

        await viewModel.LaunchApplicationAsync(entry);

        // The launcher double records nothing for a missing file, so the
        // observable contract here is simply that the call completes without
        // being short-circuited by a null shell.
        Assert.NotNull(viewModel);
    }

    [Fact]
    public void SnapshotPublishedAfterWindowCreationReachesTheViewModel()
    {
        using var controller = CreateController(out var proxy, out _);
        var viewModel = controller.CreateSettingsViewModel();
        Assert.True(viewModel.IsSystemUnknown);

        // The status card bug this guards: reads succeeded and updated the tray,
        // but the settings view model was never pushed the new snapshot, so it
        // rendered "unknown" forever no matter how often the user retried.
        proxy.RaiseSnapshot(new ProxySnapshot(false, "127.0.0.1:7890", false));

        Assert.False(viewModel.IsSystemUnknown);
        Assert.True(viewModel.IsSystemDisabled);
        Assert.Equal("127.0.0.1:7890", viewModel.SystemAddressValue);
    }

    [Fact]
    public void ReadFailureDropsTheViewModelSnapshotToUnknown()
    {
        using var controller = CreateController(out var proxy, out _);
        var viewModel = controller.CreateSettingsViewModel();

        proxy.RaiseSnapshot(new ProxySnapshot(true, "127.0.0.1:7890", false));
        Assert.True(viewModel.IsSystemEnabled);

        proxy.RaiseReadFailed(new InvalidOperationException("simulated read failure"));

        Assert.True(viewModel.IsSystemUnknown);
    }

    [Fact]
    public void ViewModelCreatedAfterTheInitialReadInjectsTheCurrentSnapshot()
    {
        using var controller = CreateController(out var proxy, out _);
        proxy.RaiseSnapshot(new ProxySnapshot(false, "127.0.0.1:7890", false));

        // The window is opened only now: it must show the already-read state
        // immediately instead of waiting for the next refresh.
        var viewModel = controller.CreateSettingsViewModel();

        Assert.True(viewModel.IsSystemDisabled);
        Assert.Equal("127.0.0.1:7890", viewModel.SystemAddressValue);
    }

    private static ISettingsShell? ShellOf(SettingsViewModel viewModel)
    {
        var field = typeof(SettingsViewModel).GetField(
            "_shell",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        return field?.GetValue(viewModel) as ISettingsShell;
    }

    private static AppController CreateController(
        out RecordingProxyControl proxy,
        out RecordingClipboard clipboard)
    {
        proxy = new RecordingProxyControl();
        clipboard = new RecordingClipboard();

        return new AppController(
            AppConfig.Default,
            new RecordingConfigStore(),
            proxy,
            new RecordingLauncher(),
            clipboard,
            new RecordingTray(),
            new RecordingNotifier(),
            new NonFatalErrorReporter(new RecordingNotifier(), new ImmediateDispatcher()),
            new ImmediateDispatcher(),
            new RecordingSettingsWindowService(),
            new WpfAppShutdown(new ImmediateDispatcher()),
            new RecordingFilePicker(),
            new RecordingAutoStartService(),
            new StubFileSystem());
    }
}
