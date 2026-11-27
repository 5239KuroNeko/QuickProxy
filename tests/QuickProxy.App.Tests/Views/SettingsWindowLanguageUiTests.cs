using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using QuickProxy.App.Services;
using QuickProxy.App.Properties;
using QuickProxy.App.Tests.Fakes;
using QuickProxy.App.ViewModels;
using QuickProxy.App.Views;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Tests.Views;

/// <summary>
/// Exercises startup culture and language selector wiring against the real XAML
/// without starting the tray runtime or touching the system proxy.
/// </summary>
[Collection(WpfUiTestGroup.Name)]
public sealed class SettingsWindowLanguageUiTests
{
    private readonly WpfUiHost _host;

    public SettingsWindowLanguageUiTests(WpfUiHost host) => _host = host;

    [Theory]
    [InlineData("en", "zh-CN", "Save configuration")]
    [InlineData("ja", "zh-CN", "設定を保存")]
    [InlineData("zh-CN", "en", "保存配置")]
    [InlineData(null, "zh-TW", "保存配置")]
    [InlineData(null, "en-GB", "Save configuration")]
    [InlineData(null, "ja-JP", "設定を保存")]
    [InlineData(null, "fr-FR", "Save configuration")]
    public void ConfiguredLanguageSurvivesStartupExecutionContextAndLaterWindowCreation(
        string? language, string callbackCulture, string expectedSaveText)
    {
        _host.Run(() =>
        {
            var previousCulture = CultureInfo.CurrentUICulture;
            var previousDefault = CultureInfo.DefaultThreadCurrentUICulture;
            var previousResources = Resources.Culture;
            SettingsWindow? window = null;
            try
            {
                Resources.Culture = null;
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(callbackCulture);
                // Async OnStartup has its own execution context. Native input and
                // later dispatcher callbacks need not inherit that context.
                ExecutionContext.Run(ExecutionContext.Capture()!, _ =>
                {
                    App.UseConfiguredCulture(language);
                    Assert.Equal(expectedSaveText, Resources.SaveButton);
                }, null);

                Assert.Equal(callbackCulture, CultureInfo.CurrentUICulture.Name);
                Assert.Equal(expectedSaveText, Resources.SaveButton);
                var config = new AppConfig(1, AppConfig.Default.ProxyAddress, [], language: language);
                var viewModel = new SettingsViewModel(
                    config, new RecordingConfigStore { Config = config },
                    static (_, _) => Task.CompletedTask, new RecordingNotifier(),
                    autoStartService: new RecordingAutoStartService());
                window = new SettingsWindow
                {
                    DataContext = viewModel,
                    AllowClose = true,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = -4000,
                    Top = -4000,
                };
                window.Show();
                _host.Pump();

                Assert.NotNull(WpfVisualTree.FindButtonByContent(window, expectedSaveText));
                Assert.Equal(language, viewModel.Language);
                Assert.False(viewModel.ShowLanguageRestartHint);
            }
            finally
            {
                _host.ResetInputState();
                window?.Close();
                _host.Pump();
                Resources.Culture = previousResources;
                CultureInfo.DefaultThreadCurrentUICulture = previousDefault;
                CultureInfo.CurrentUICulture = previousCulture;
            }
        });
    }

    [Fact]
    public void LanguageSelectorOffersSystemChineseEnglishJapaneseAndSavesTheChoice()
    {
        _host.Run(() =>
        {
            var store = new RecordingConfigStore();
            var viewModel = new SettingsViewModel(
                AppConfig.Default,
                store,
                static (_, _) => Task.CompletedTask,
                new RecordingNotifier(),
                null,
                new RecordingAutoStartService());
            var window = new SettingsWindow
            {
                DataContext = viewModel,
                ShowInTaskbar = false,
                ShowActivated = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -4000,
                Top = -4000,
            };

            try
            {
                window.Show();
                _host.Pump();

                window.NavigateTo(SettingsPage.Startup);
                _host.Pump();
                var restartHint = WpfVisualTree.RequireNamed<TextBlock>(window, "LanguageRestartHintText");
                Assert.Equal(Visibility.Collapsed, restartHint.Visibility);
                var selector = WpfVisualTree.RequireNamed<ComboBox>(window, "LanguageComboBox");
                Assert.Equal(4, selector.Items.Count);
                Assert.Equal(
                    [Resources.LanguageSystemOption, Resources.LanguageChineseOption, "English", "日本語"],
                    selector.Items.Cast<ComboBoxItem>().Select(item => (string)item.Content));

                // No saved language yet, so "follow system" is selected.
                Assert.Equal(0, selector.SelectedIndex);
                Assert.Null(viewModel.Language);

                // The chevron is a glyph inside the drop-down button; it must be
                // vertically centred on the control. Stretch leaves it hugging the
                // top edge, which is what the screenshot showed.
                var chevron = WpfVisualTree.Descendants<TextBlock>(selector)
                    .Single(block => block.Text == "\u25BE");
                Assert.True(chevron.ActualHeight > 0, "The chevron was not laid out.");
                Assert.True(
                    chevron.ActualHeight < selector.ActualHeight - 2,
                    $"The chevron stretched to {chevron.ActualHeight}px inside a {selector.ActualHeight}px control.");
                var chevronCentre = chevron.TranslatePoint(new Point(0, chevron.ActualHeight / 2), selector).Y;
                Assert.InRange(chevronCentre, (selector.ActualHeight / 2) - 1, (selector.ActualHeight / 2) + 1);

                selector.SelectedIndex = 1;
                _host.Pump();
                Assert.Equal("zh-CN", viewModel.Language);

                selector.SelectedIndex = 2;
                _host.Pump();
                Assert.Equal("en", viewModel.Language);
                Assert.True(restartHint.IsVisible);

                WpfVisualTree.FindButtonByContent(window, Resources.SaveButton)
                    .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                _host.Pump();

                Assert.Equal("en", Assert.Single(store.Saves).Language);
                Assert.Equal(Resources.SaveSucceeded + Resources.SavedLanguageRestartRequired, viewModel.SuccessMessage);
                Assert.False(viewModel.IsDirty);
                Assert.True(restartHint.IsVisible);
                window.Hide();
                window.Show();
                _host.Pump();
                Assert.True(restartHint.IsVisible);
            }
            finally
            {
                // Clear process-wide focus before teardown so the next test in the
                // collection does not inherit this window's focused element.
                _host.ResetInputState();
                window.AllowClose = true;
                window.Close();
                _host.Pump();
            }
        });
    }
}
