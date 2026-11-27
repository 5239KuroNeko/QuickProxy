using QuickProxy.App.Controller;
using QuickProxy.App.Properties;
using QuickProxy.App.Models;
using QuickProxy.App.Services;
using QuickProxy.App.Tests.Fakes;
using QuickProxy.Core.Configuration;
using QuickProxy.Core.Contracts;
using QuickProxy.Core.Launching;
using QuickProxy.Core.Proxy;

namespace QuickProxy.App.Tests.Controller;

public sealed class AppControllerTests
{
    [Fact]
    public async Task CopyCommandWorksWhenSystemProxyIsDisabled()
    {
        var context = CreateContext();
        context.Proxy.RaiseSnapshot(new ProxySnapshot(false, "external.example:8080", false));

        await context.Controller.CopyCommandAsync(ShellKind.Cmd);

        var expected = ShellCommandBuilder.Build(
            ShellKind.Cmd,
            ProxyEndpoint.Parse("http://127.0.0.1:7890"));
        Assert.Equal(expected, context.Clipboard.Text);
        Assert.Contains(context.Notifier.Messages, message => message.Kind == UserNotificationKind.Info);
    }

    [Fact]
    public async Task CopyFailureIsShownInsteadOfThrowing()
    {
        var context = CreateContext();
        context.Clipboard.ThrowOnSet = true;

        await context.Controller.CopyCommandAsync(ShellKind.PowerShell);

        Assert.Contains(
            context.Notifier.Messages,
            message => message.Kind == UserNotificationKind.Error &&
                       message.Message.Contains(Resources.ErrorCopyCommandFailed.Replace("{0}", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal));
    }

    [Fact]
    public async Task LaunchApplicationWorksWhenSystemProxyIsDisabled()
    {
        var executable = Path.Combine(Path.GetTempPath(), $"quickproxy-launch-{Guid.NewGuid():N}.exe");
        await File.WriteAllBytesAsync(executable, []);
        try
        {
            var entry = new AppEntry(Guid.NewGuid(), "Demo", executable, "--flag", Path.GetTempPath());
            var context = CreateContext(ConfigWith(entry));
            context.Proxy.RaiseSnapshot(new ProxySnapshot(false, "external.example:8080", false));

            await context.Controller.LaunchApplicationAsync(entry);

            var spec = Assert.Single(context.Launcher.Specs);
            Assert.Equal(executable, spec.FileName);
            Assert.Equal("--flag", spec.Arguments);
            Assert.Equal("http://127.0.0.1:7890", spec.EnvironmentOverrides["HTTP_PROXY"]);
            Assert.Empty(context.Notifier.Messages);
        }
        finally
        {
            File.Delete(executable);
        }
    }

    [Fact]
    public async Task LaunchFailureIsShownInsteadOfThrowing()
    {
        var missing = new AppEntry(
            Guid.NewGuid(),
            "Missing",
            Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.exe"),
            string.Empty,
            null);
        var context = CreateContext(ConfigWith(missing));

        await context.Controller.LaunchApplicationAsync(missing);

        Assert.Contains(
            context.Notifier.Messages,
            message => message.Kind == UserNotificationKind.Error &&
                       message.Message.Contains("Missing", StringComparison.Ordinal));
    }

    [Fact]
    public void ReadFailureClearsKnownStateAndNeverShowsEnabled()
    {
        var context = CreateContext();
        context.Proxy.RaiseSnapshot(new ProxySnapshot(true, "external.example:8080", false));
        Assert.Equal(ProxyMenuState.Enabled, context.Controller.Menu.State);

        context.Proxy.RaiseReadFailed(new SystemProxyException("registry read failed"));

        Assert.Equal(ProxyMenuState.Unknown, context.Controller.Menu.State);
        Assert.DoesNotContain("external.example:8080", context.Controller.Menu.AddressText, StringComparison.Ordinal);
        Assert.Equal(ProxyMenuState.Unknown, context.Tray.LastMenu!.State);
        Assert.Contains(
            context.Notifier.Messages,
            message => message.Kind == UserNotificationKind.Error);
    }

    [Fact]
    public void RepeatedReadFailuresAreThrottled()
    {
        var context = CreateContext();
        var errorCountBefore = context.Notifier.Messages.Count;

        context.Proxy.RaiseReadFailed(new SystemProxyException("first"));
        context.Proxy.RaiseReadFailed(new SystemProxyException("second"));
        Assert.Equal(errorCountBefore + 1, context.Notifier.Messages.Count);

        context.Clock.Advance(TimeSpan.FromSeconds(6));
        context.Proxy.RaiseReadFailed(new SystemProxyException("third"));
        Assert.Equal(errorCountBefore + 2, context.Notifier.Messages.Count);
    }

    [Fact]
    public void BackgroundOperationFailureIsVisibleAndDeduplicated()
    {
        var context = CreateContext();

        context.Proxy.RaiseOperationFailed(new SystemProxyException("restore write failed"));
        context.Proxy.RaiseOperationFailed(new SystemProxyException("restore write failed"));

        var message = Assert.Single(context.Notifier.Messages);
        Assert.Equal(UserNotificationKind.Error, message.Kind);
        Assert.Contains("restore write failed", message.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnknownStateRetriesReadInsteadOfGuessingAToggle()
    {
        var context = CreateContext();
        context.Proxy.RaiseReadFailed(new SystemProxyException("registry read failed"));
        Assert.Equal(ProxyMenuState.Unknown, context.Controller.Menu.State);

        await context.Controller.ToggleProxyAsync();

        Assert.Single(context.Proxy.RefreshCalls);
        Assert.Empty(context.Proxy.ToggleCalls);
    }

    [Fact]
    public async Task ExitFailureKeepsApplicationAndTrayAlive()
    {
        var context = CreateContext();
        context.Proxy.ExitResult = false;
        context.Proxy.LastExitFailure = new SystemProxyException("cannot disable proxy");

        var exited = await context.Controller.RequestExitAsync(CancellationToken.None);

        Assert.False(exited);
        Assert.Equal(0, context.Shutdown.Count);
        Assert.False(context.Tray.Disposed);
        Assert.False(context.Proxy.Disposed);
        Assert.Contains(
            context.Notifier.Messages,
            message => message.Kind == UserNotificationKind.Error &&
                       message.Message.Contains(Resources.ErrorExitProxyVerificationFailed, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ExitSuccessAwaitsDisableBeforeShutdown()
    {
        var context = CreateContext();
        var order = new List<string>();
        context.Proxy.OnExit = () => order.Add("exit");
        context.Shutdown.OnShutdown = () => order.Add("shutdown");

        var exited = await context.Controller.RequestExitAsync(CancellationToken.None);

        Assert.True(exited);
        Assert.Equal(["exit", "shutdown"], order);
        Assert.Equal(1, context.Shutdown.Count);
        Assert.True(context.SettingsWindows.PreparedForShutdown);
    }

    [Fact]
    public async Task ExitExceptionIsReportedAndKeepsApplicationAlive()
    {
        var context = CreateContext();
        context.Proxy.ExitException = new SystemProxyException("registry write failed");

        var exited = await context.Controller.RequestExitAsync(CancellationToken.None);

        Assert.False(exited);
        Assert.Equal(0, context.Shutdown.Count);
        Assert.False(context.Tray.Disposed);
        Assert.Contains(
            context.Notifier.Messages,
            message => message.Kind == UserNotificationKind.Error);
    }

    [Fact]
    public void DisposeUnsubscribesAndReleasesTrayAndProxy()
    {
        var context = CreateContext();
        context.Proxy.RaiseSnapshot(new ProxySnapshot(true, "external.example:8080", false));
        var updates = context.Tray.Updates.Count;

        context.Controller.Dispose();
        context.Proxy.RaiseSnapshot(new ProxySnapshot(false, "changed.example:8080", false));

        Assert.True(context.Proxy.Disposed);
        Assert.True(context.Tray.Disposed);
        Assert.Equal(updates, context.Tray.Updates.Count);
    }

    [Fact]
    public async Task SavingNewEndpointRefreshesCoordinatorImmediately()
    {
        var context = CreateContext();
        var viewModel = context.Controller.CreateSettingsViewModel();
        viewModel.ProxyAddress = "127.0.0.1:8090";

        var saved = await viewModel.SaveAsync(CancellationToken.None);

        Assert.True(saved);
        var refresh = Assert.Single(context.Proxy.RefreshCalls);
        Assert.Equal("http://127.0.0.1:8090", refresh.HttpUri);
        Assert.Contains(
            context.Tray.Updates,
            menu => menu.Applications.Count == context.Controller.Menu.Applications.Count);
    }

    [Fact]
    public void StartBeginsInitialRefreshWithoutReportingEnabledState()
    {
        var context = CreateContext();

        context.Controller.Start();

        Assert.Single(context.Proxy.RefreshCalls);
        Assert.Equal(ProxyMenuState.Unknown, context.Controller.Menu.State);
    }

    [Fact]
    public void FirstRunOpensSettingsWithoutWritingTheProxy()
    {
        var context = CreateContext(firstRun: true);

        context.Controller.Start();

        Assert.Single(context.SettingsWindows.Shown);
        // The startup read is allowed (read-only); no toggle/exit write may happen.
        Assert.Single(context.Proxy.RefreshCalls);
        Assert.Empty(context.Proxy.ToggleCalls);
        Assert.Equal(0, context.Proxy.ExitCalls);
    }

    [Fact]
    public void NormalStartDoesNotOpenSettings()
    {
        var context = CreateContext();

        context.Controller.Start();

        Assert.Empty(context.SettingsWindows.Shown);
    }

    [Fact]
    public async Task TrayAutoStartToggleUsesInjectedServiceAndFlipsCheckState()
    {
        var context = CreateContext();
        context.AutoStart.Enabled = false;

        await context.Controller.ToggleAutoStartAsync();

        Assert.True(context.AutoStart.Enabled);
        Assert.Equal(1, context.AutoStart.EnableCalls);
        Assert.True(context.Controller.Menu.AutoStartEnabled);
        Assert.Contains(
            context.Notifier.Messages,
            message => message.Kind == UserNotificationKind.Info);

        await context.Controller.ToggleAutoStartAsync();

        Assert.False(context.AutoStart.Enabled);
        Assert.Equal(1, context.AutoStart.DisableCalls);
        Assert.False(context.Controller.Menu.AutoStartEnabled);
    }

    private static ControllerContext CreateContext(AppConfig? config = null, bool firstRun = false)
    {
        var clock = new MutableClock();
        var notifier = new RecordingNotifier();
        var dispatcher = new ImmediateDispatcher();
        var reporter = new NonFatalErrorReporter(notifier, dispatcher, clock.Read);
        var proxy = new RecordingProxyControl();
        var tray = new RecordingTray();
        var store = new RecordingConfigStore { Config = config ?? AppConfig.Default };
        var shutdown = new RecordingShutdown();
        var clipboard = new RecordingClipboard();
        var launcher = new RecordingLauncher();
        var settingsWindows = new RecordingSettingsWindowService();
        var autoStart = new RecordingAutoStartService();
        var controller = new AppController(
            config ?? AppConfig.Default,
            store,
            proxy,
            launcher,
            clipboard,
            tray,
            notifier,
            reporter,
            dispatcher,
            settingsWindows,
            shutdown,
            new RecordingFilePicker(),
            autoStart,
            new StubFileSystem(),
            showFirstUseNotice: firstRun);
        return new ControllerContext(
            controller,
            proxy,
            tray,
            notifier,
            clipboard,
            launcher,
            settingsWindows,
            shutdown,
            clock,
            autoStart);
    }

    private static AppConfig ConfigWith(params AppEntry[] entries) =>
        new(1, "http://127.0.0.1:7890", entries);

    private sealed record ControllerContext(
        AppController Controller,
        RecordingProxyControl Proxy,
        RecordingTray Tray,
        RecordingNotifier Notifier,
        RecordingClipboard Clipboard,
        RecordingLauncher Launcher,
        RecordingSettingsWindowService SettingsWindows,
        RecordingShutdown Shutdown,
        MutableClock Clock,
        RecordingAutoStartService AutoStart);
}
