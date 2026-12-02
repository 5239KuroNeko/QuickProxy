using QuickProxy.App.Properties;
using QuickProxy.App.Services;
using QuickProxy.App.Tests.Fakes;
using QuickProxy.App.ViewModels;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Tests.ViewModels;

public sealed class SettingsViewModelShortcutTests
{
    [Fact]
    public void CreateDesktopShortcutRequiresConfiguredSelection()
    {
        var shortcuts = new RecordingShortcutService();
        var viewModel = Create(shortcuts);

        Assert.False(viewModel.CreateDesktopShortcut());
        Assert.Equal(0, shortcuts.Calls);
        Assert.Equal(Resources.SelectApplicationFirstExecutable, viewModel.ErrorMessage);
        Assert.Equal(false, viewModel.DesktopShortcutSucceeded);
    }

    [Fact]
    public void CreateDesktopShortcutDelegatesToService()
    {
        var shortcuts = new RecordingShortcutService { PathToReturn = @"C:\Desktop\Discord (quickproxy).lnk" };
        var viewModel = Create(shortcuts);
        viewModel.AddApplication();
        viewModel.SelectedApplication!.Name = "Discord";
        viewModel.SelectedApplication.ExecutablePath = @"C:\Apps\Discord\Discord.exe";

        Assert.True(viewModel.CreateDesktopShortcut());

        Assert.Equal(1, shortcuts.Calls);
        Assert.Equal(AppShortcutLocation.Desktop, shortcuts.LastLocation);
        Assert.Equal(
            Resources.ApplicationsShortcutCreated.Replace("{0}", shortcuts.PathToReturn, StringComparison.Ordinal),
            viewModel.SuccessMessage);
        Assert.Null(viewModel.ErrorMessage);
        Assert.True(viewModel.DesktopShortcutSucceeded);
    }

    [Fact]
    public void CreateStartMenuShortcutReportsServiceFailures()
    {
        var shortcuts = new RecordingShortcutService
        {
            ThrowOnCreate = new IOException("disk full"),
        };
        var viewModel = Create(shortcuts);
        viewModel.AddApplication();
        viewModel.SelectedApplication!.Name = "Discord";
        viewModel.SelectedApplication.ExecutablePath = @"C:\Apps\Discord\Discord.exe";

        Assert.False(viewModel.CreateStartMenuShortcut());

        Assert.Equal(AppShortcutLocation.StartMenu, shortcuts.LastLocation);
        Assert.Contains("disk full", viewModel.ErrorMessage, StringComparison.Ordinal);
        Assert.Null(viewModel.SuccessMessage);
        Assert.Equal(false, viewModel.StartMenuShortcutSucceeded);
    }

    private static SettingsViewModel Create(IAppShortcutService shortcuts) =>
        new(
            AppConfig.Default,
            new RecordingConfigStore(),
            static (_, _) => Task.CompletedTask,
            new RecordingNotifier(),
            new RecordingFilePicker(),
            new RecordingAutoStartService(),
            appShortcutService: shortcuts);

    private sealed class RecordingShortcutService : IAppShortcutService
    {
        public int Calls { get; private set; }

        public AppShortcutLocation? LastLocation { get; private set; }

        public string PathToReturn { get; set; } = @"C:\Desktop\App (quickproxy).lnk";

        public Exception? ThrowOnCreate { get; set; }

        public string Create(AppEntry entry, AppShortcutLocation location)
        {
            Calls++;
            LastLocation = location;
            if (ThrowOnCreate is not null)
            {
                throw ThrowOnCreate;
            }

            return PathToReturn;
        }
    }
}
