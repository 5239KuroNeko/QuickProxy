using QuickProxy.App.Services;
using QuickProxy.App.Tests.Fakes;
using QuickProxy.App.ViewModels;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Tests.ViewModels;

/// <summary>
/// Revert rebuilds the app list from the saved document. Those rows must get the
/// same icon provider as the initial load, otherwise remove → undo leaves every
/// restored row on its monogram.
/// </summary>
public sealed class SettingsViewModelRevertIconTests
{
    [Fact]
    public void RevertChangesRestoresApplicationIcons()
    {
        var entry = new AppEntry(
            Guid.NewGuid(),
            "Antigravity",
            @"C:\Apps\Antigravity\Antigravity.exe",
            arguments: null,
            workingDirectory: null);
        var config = new AppConfig(1, "http://127.0.0.1:7890", [entry]);
        var icon = new object();
        var viewModel = new SettingsViewModel(
            config,
            new RecordingConfigStore(),
            static (_, _) => Task.CompletedTask,
            new RecordingNotifier(),
            iconProvider: new StubIconProvider(icon));

        Assert.True(viewModel.Applications[0].HasIcon);
        Assert.Same(icon, viewModel.Applications[0].Icon);

        Assert.True(viewModel.RemoveApplication(viewModel.Applications[0]));
        Assert.Empty(viewModel.Applications);

        viewModel.RevertChanges();

        Assert.Single(viewModel.Applications);
        Assert.True(viewModel.Applications[0].HasIcon);
        Assert.Same(icon, viewModel.Applications[0].Icon);
    }

    private sealed class StubIconProvider(object? icon) : IApplicationIconProvider
    {
        public object? GetIcon(string executablePath) => icon;
    }
}
