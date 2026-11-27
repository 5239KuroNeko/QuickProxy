using QuickProxy.App.Properties;
using QuickProxy.App.Tests.Fakes;
using QuickProxy.App.ViewModels;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Tests.ViewModels;

public sealed class SettingsViewModelLanguageTests
{
    private static readonly string[] SupportedLanguages = ["zh-CN", "en", "ja"];

    [Fact]
    public void LanguageStartsFromTheSavedConfiguration()
    {
        var config = new AppConfig(1, "http://127.0.0.1:7890", [], language: "ja");
        var store = new RecordingConfigStore { Config = config };
        var viewModel = Create(config, store);

        Assert.Equal("ja", viewModel.Language);
    }

    [Fact]
    public async Task ChangedLanguageIsSavedToTheConfiguration()
    {
        var store = new RecordingConfigStore();
        var config = AppConfig.Default;
        var viewModel = Create(config, store);

        viewModel.Language = "en";
        Assert.True(await viewModel.SaveAsync(CancellationToken.None));

        Assert.Equal("en", Assert.Single(store.Saves).Language);
        Assert.Contains(Resources.SavedLanguageRestartRequired, viewModel.SuccessMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnchangedLanguageCannotLeaveTheEditorDirty()
    {
        var store = new RecordingConfigStore();
        var config = AppConfig.Default;
        var viewModel = Create(config, store);

        viewModel.Language = "en";
        Assert.True(await viewModel.SaveAsync(CancellationToken.None));
        Assert.True(await viewModel.SaveAsync(CancellationToken.None));

        Assert.Equal("en", store.Saves[^1].Language);
        Assert.Equal(Resources.SaveSucceeded, viewModel.SuccessMessage);
    }

    [Fact]
    public async Task RestartHintPersistsAfterSaveRepeatedSaveAndRevert()
    {
        var config = new AppConfig(1, AppConfig.Default.ProxyAddress, [], language: "zh-CN");
        var viewModel = Create(config);
        Assert.False(viewModel.ShowLanguageRestartHint);

        viewModel.Language = "en";
        Assert.True(viewModel.ShowLanguageRestartHint);
        Assert.True(await viewModel.SaveAsync(CancellationToken.None));
        Assert.False(viewModel.IsLanguageChanged);
        Assert.False(viewModel.IsDirty);
        Assert.True(viewModel.ShowLanguageRestartHint);

        Assert.True(await viewModel.SaveAsync(CancellationToken.None));
        Assert.True(viewModel.ShowLanguageRestartHint);
        viewModel.Language = "ja";
        viewModel.RevertChanges();
        Assert.Equal("en", viewModel.Language);
        Assert.True(viewModel.ShowLanguageRestartHint);
    }

    [Fact]
    public async Task SavingTheOriginalLanguageClearsThePendingRestart()
    {
        var config = new AppConfig(1, AppConfig.Default.ProxyAddress, [], language: "zh-CN");
        var viewModel = Create(config);
        viewModel.Language = "en";
        Assert.True(await viewModel.SaveAsync(CancellationToken.None));

        viewModel.Language = "zh-CN";
        // Until saved, restarting still applies the saved English preference.
        Assert.True(viewModel.ShowLanguageRestartHint);
        Assert.True(await viewModel.SaveAsync(CancellationToken.None));
        Assert.False(viewModel.ShowLanguageRestartHint);
    }

    [Fact]
    public void RevertingAnUnsavedLanguageChangeClearsTheHint()
    {
        var viewModel = Create(AppConfig.Default);
        viewModel.Language = "en";
        Assert.True(viewModel.ShowLanguageRestartHint);
        viewModel.RevertChanges();
        Assert.False(viewModel.ShowLanguageRestartHint);
    }

    [Fact]
    public async Task FollowSystemClearsTheLanguage()
    {
        var config = new AppConfig(1, "http://127.0.0.1:7890", [], language: "en");
        var store = new RecordingConfigStore { Config = config };
        var viewModel = Create(config, store);

        viewModel.Language = null;
        Assert.True(await viewModel.SaveAsync(CancellationToken.None));

        Assert.Null(Assert.Single(store.Saves).Language);
    }

    [Fact]
    public void OnlySupportedLanguageCodesAreAccepted()
    {
        var config = AppConfig.Default;
        var store = new RecordingConfigStore { Config = config };
        var viewModel = Create(config, store);

        Assert.Null(SettingsViewModel.NormalizeLanguage("fr"));
        foreach (var language in SupportedLanguages)
        {
            Assert.Equal(language, SettingsViewModel.NormalizeLanguage(language));
        }

        Assert.Null(SettingsViewModel.NormalizeLanguage(null));
    }

    private static SettingsViewModel Create(AppConfig config) => Create(config, new RecordingConfigStore { Config = config });

    private static SettingsViewModel Create(AppConfig config, RecordingConfigStore store) =>
        new(
            config,
            store,
            static (_, _) => Task.CompletedTask,
            new RecordingNotifier(),
            autoStartService: new RecordingAutoStartService());
}
