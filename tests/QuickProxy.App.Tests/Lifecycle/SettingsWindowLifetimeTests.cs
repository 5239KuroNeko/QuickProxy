using QuickProxy.App.Services;
using QuickProxy.App.Tests.Fakes;
using QuickProxy.App.ViewModels;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Tests.Lifecycle;

public sealed class SettingsWindowLifetimeTests
{
    [Fact]
    public void ClosingSettingsWindowOnlyHidesIt()
    {
        var window = new FakeSettingsWindow();
        _ = new SettingsWindowController(window);

        var cancelled = window.RaiseClosing();

        Assert.True(cancelled);
        Assert.Equal(1, window.HideCount);
        Assert.True(window.IsVisible == false);
    }

    [Fact]
    public void VerifiedShutdownAllowsWindowToCloseWithoutHiding()
    {
        var window = new FakeSettingsWindow();
        var controller = new SettingsWindowController(window) { AllowClose = true };

        var cancelled = window.RaiseClosing();

        Assert.False(cancelled);
        Assert.Equal(0, window.HideCount);
    }

    [Fact]
    public void SettingsWindowServiceReusesOneWindowWhenReopened()
    {
        var dispatcher = new ImmediateDispatcher();
        var factoryCalls = 0;
        var window = new FakeSettingsWindow();
        var service = new SettingsWindowService(
            dispatcher,
            () =>
            {
                factoryCalls++;
                return window;
            });
        var viewModel = new SettingsViewModel(
            AppConfig.Default,
            new RecordingConfigStore(),
            (_, _) => Task.CompletedTask,
            new RecordingNotifier());
        var otherViewModel = new SettingsViewModel(
            AppConfig.Default,
            new RecordingConfigStore(),
            (_, _) => Task.CompletedTask,
            new RecordingNotifier());

        service.ShowSettings(viewModel);
        service.ShowSettings(otherViewModel);

        Assert.Equal(1, factoryCalls);
        Assert.Equal(2, window.ShowCount);
        Assert.Same(otherViewModel, window.DataContext);
        Assert.True(window.RaiseClosing());
        Assert.Equal(1, window.HideCount);
    }

    [Fact]
    public void SettingsWindowServiceNavigatesSurfaceToRequestedPage()
    {
        var dispatcher = new ImmediateDispatcher();
        var window = new FakeSettingsWindow();
        var service = new SettingsWindowService(dispatcher, () => window);
        var viewModel = new SettingsViewModel(
            AppConfig.Default,
            new RecordingConfigStore(),
            (_, _) => Task.CompletedTask,
            new RecordingNotifier());

        service.ShowSettings(viewModel, SettingsPage.Applications);
        service.ShowSettings(viewModel, SettingsPage.Startup);

        Assert.Equal([SettingsPage.Applications, SettingsPage.Startup], window.Navigations);
        Assert.Equal(2, window.ShowCount);
    }
}
