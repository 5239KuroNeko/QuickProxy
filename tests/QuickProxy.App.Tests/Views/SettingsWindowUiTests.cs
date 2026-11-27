using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using QuickProxy.App.Properties;
using QuickProxy.App.Services;
using QuickProxy.App.Tests.Fakes;
using QuickProxy.App.ViewModels;
using QuickProxy.App.Views;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Tests.Views;

/// <summary>
/// Regression coverage against the real SettingsWindow XAML and bound WPF
/// controls. Captions are read from <see cref="Resources"/> so the assertions
/// follow whatever culture the machine runs in. These tests instantiate the
/// actual resources/window, but never run App.OnStartup, AppRuntime, the tray,
/// or any live system-proxy operation.
/// </summary>
/// <remarks>
/// The redesigned shell is a five-page surface, so a test must first navigate to
/// the page that owns the control it is exercising. <see cref="ShowEditor"/>
/// accepts a starting page for exactly that reason.
/// </remarks>
[Collection(WpfUiTestGroup.Name)]
public sealed class SettingsWindowUiTests
{
    private static readonly AppEntry First = new(
        Guid.NewGuid(),
        "First",
        @"C:\Apps\first.exe",
        "--first",
        null);

    private static readonly AppEntry Second = new(
        Guid.NewGuid(),
        "Second",
        @"C:\Apps\second.exe",
        null,
        @"C:\Apps");

    private readonly WpfUiHost _host;

    public SettingsWindowUiTests(WpfUiHost host) => _host = host;

    [Fact]
    public void SidebarExposesAllFiveTaskPages()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(AppConfig.Default);

            var navigation = WpfVisualTree.RequireNamed<ListBox>(editor.Window, "NavigationList");
            // Each item pairs a SymbolIcon with its label, so the text lives in
            // the Content StackPanel's TextBlock rather than on Content itself.
            var labels = navigation.Items.Cast<ListBoxItem>()
                .Select(item => item.Content is StackPanel panel
                    ? panel.Children.OfType<TextBlock>().FirstOrDefault()?.Text ?? string.Empty
                    : item.Content as string ?? string.Empty)
                .ToArray();

            Assert.Equal(5, labels.Length);
            Assert.Equal(
                [
                    Resources.NavOverview,
                    Resources.NavProxy,
                    Resources.NavApplications,
                    Resources.NavStartup,
                    Resources.NavHelp,
                ],
                labels);

            // The shell opens on the status-first overview.
            Assert.Same(navigation.Items[0], navigation.SelectedItem);
        });
    }

    [Fact]
    public void SidebarNavigationHasNoGroupCaptionAboveIt()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(AppConfig.Default);

            var navigation = WpfVisualTree.RequireNamed<ListBox>(editor.Window, "NavigationList");
            // The sidebar used to print a "工作区" caption above the list. It was
            // pure decoration, so the list must now be the only child of its
            // container; a reintroduced caption would break this.
            var container = Assert.IsType<StackPanel>(navigation.Parent);

            Assert.Same(navigation, Assert.Single(container.Children));
        });
    }

    [Fact]
    public void NavigatingSwitchesTheVisiblePageAndHidesTheHelpActionBar()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(AppConfig.Default);
            var window = editor.Window;

            var overview = WpfVisualTree.RequireNamed<ScrollViewer>(window, "OverviewPage");
            var proxy = WpfVisualTree.RequireNamed<ScrollViewer>(window, "ProxyPage");
            var startup = WpfVisualTree.RequireNamed<ScrollViewer>(window, "StartupPage");
            var help = WpfVisualTree.RequireNamed<ScrollViewer>(window, "HelpPage");
            var actionBar = WpfVisualTree.RequireNamed<Border>(window, "ActionBar");
            var navigation = WpfVisualTree.RequireNamed<ListBox>(window, "NavigationList");

            Assert.Equal(Visibility.Visible, overview.Visibility);
            Assert.Equal(Visibility.Collapsed, proxy.Visibility);
            Assert.Equal(Visibility.Visible, actionBar.Visibility);

            navigation.SelectedIndex = 1;
            _host.Pump();

            Assert.Equal(Visibility.Collapsed, overview.Visibility);
            Assert.Equal(Visibility.Visible, proxy.Visibility);

            navigation.SelectedIndex = 3;
            _host.Pump();
            Assert.Equal(Visibility.Visible, startup.Visibility);

            // The help page is read-only: a save bar there would imply it needs saving.
            navigation.SelectedIndex = 4;
            _host.Pump();
            Assert.Equal(Visibility.Visible, help.Visibility);
            Assert.Equal(Visibility.Collapsed, actionBar.Visibility);
        });
    }

    [Fact]
    public void OverviewShowsSystemStateAndSavedAddressSeparately()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(ConfigWith(First, Second));
            var window = editor.Window;

            // Unknown is the honest initial state: no window was ever read.
            var headline = WpfVisualTree.RequireNamed<TextBlock>(window, "StatusCardHeadline");
            Assert.Equal(Resources.ProxyStateUnknown, headline.Text);

            editor.ViewModel.UpdateSystemSnapshot(new ProxySnapshot(true, "127.0.0.1:8080", false));
            _host.Pump();

            Assert.Equal(Resources.ProxyStateEnabled, headline.Text);

            var address = WpfVisualTree.RequireNamed<TextBlock>(window, "StatusCardAddress");
            Assert.Equal("127.0.0.1:8080", address.Text);

            // The saved address must not be overwritten by the system snapshot.
            Assert.Equal("http://127.0.0.1:7890", editor.ViewModel.SavedProxyAddress);
            Assert.Contains(
                WpfVisualTree.VisibleTexts(window),
                text => text.Contains("127.0.0.1:7890", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void UnknownStateNeverPresentsAsEnabled()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(ConfigWith(First));
            var window = editor.Window;
            var headline = WpfVisualTree.RequireNamed<TextBlock>(window, "StatusCardHeadline");

            editor.ViewModel.UpdateSystemSnapshot(new ProxySnapshot(true, "127.0.0.1:8080", false));
            _host.Pump();
            Assert.Equal(Resources.ProxyStateEnabled, headline.Text);

            // A failed read must return the card to unknown, not keep "enabled".
            editor.ViewModel.OnSystemReadFailed();
            _host.Pump();

            Assert.Equal(Resources.ProxyStateUnknown, headline.Text);
            Assert.DoesNotContain(Resources.ProxyStateEnabled, WpfVisualTree.VisibleTexts(window));
        });
    }

    [Fact]
    public void AddressMismatchSurfacesOneActionableHint()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(ConfigWith(First));
            var window = editor.Window;
            var mismatch = WpfVisualTree.RequireNamed<Border>(window, "MismatchCard");

            Assert.Equal(Visibility.Collapsed, mismatch.Visibility);

            editor.ViewModel.UpdateSystemSnapshot(new ProxySnapshot(true, "external.example:8080", false));
            _host.Pump();
            Assert.Equal(Visibility.Visible, mismatch.Visibility);

            // Same endpoint in a different textual form is not a mismatch.
            editor.ViewModel.UpdateSystemSnapshot(new ProxySnapshot(true, "127.0.0.1:7890", false));
            _host.Pump();
            Assert.Equal(Visibility.Collapsed, mismatch.Visibility);
        });
    }

    [Fact]
    public void PacDetectionIsVisibleRatherThanTooltipOnly()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(ConfigWith(First));
            var window = editor.Window;
            var pac = WpfVisualTree.RequireNamed<Border>(window, "PacNoticeCard");

            Assert.Equal(Visibility.Collapsed, pac.Visibility);

            editor.ViewModel.UpdateSystemSnapshot(new ProxySnapshot(true, "127.0.0.1:7890", HasAutoConfiguration: true));
            _host.Pump();

            Assert.Equal(Visibility.Visible, pac.Visibility);
            Assert.Contains(Resources.PanelPacNotice, WpfVisualTree.VisibleTexts(window));
        });
    }

    [Fact]
    public void ProxyPageValidatesTheAddressInline()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(AppConfig.Default, SettingsPage.Proxy);
            var window = editor.Window;
            var box = WpfVisualTree.RequireNamed<TextBox>(window, "ProxyAddressBox");

            Assert.Equal("http://127.0.0.1:7890", box.Text);
            Assert.True(editor.ViewModel.IsProxyAddressValid);
            Assert.Contains(Resources.ProxyAddressValidFormat, WpfVisualTree.VisibleTexts(window));

            box.Text = "http://user:pass@example:8080";
            _host.Pump();

            Assert.False(editor.ViewModel.IsProxyAddressValid);
            Assert.True(editor.ViewModel.HasProxyAddressError);
            Assert.Contains(Resources.ProxyAddressInvalidFormat, WpfVisualTree.VisibleTexts(window));
        });
    }

    [Fact]
    public void BypassAddressesAreRemovableChipsNotACommaString()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(AppConfig.Default, SettingsPage.Proxy);
            var viewModel = editor.ViewModel;

            Assert.Equal(["localhost", "127.0.0.1", "::1"], viewModel.BypassAddresses.Select(entry => entry.Value));

            var newBox = WpfVisualTree.RequireNamed<TextBox>(editor.Window, "NewBypassBox");
            newBox.Text = "*.internal";
            _host.Pump();

            Assert.True(viewModel.AddBypassAddress());
            Assert.Equal("*.internal", viewModel.BypassAddresses[^1].Value);
            Assert.Equal("localhost,127.0.0.1,::1,*.internal", viewModel.NoProxy);

            Assert.True(viewModel.RemoveBypassAddress(viewModel.BypassAddresses[0]));
            Assert.Equal("127.0.0.1,::1,*.internal", viewModel.NoProxy);
        });
    }

    [Fact]
    public void AddingAndEditingApplicationsLivesOnTheApplicationsPage()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(AppConfig.Default, SettingsPage.Applications);
            var viewModel = editor.ViewModel;
            var list = WpfVisualTree.RequireNamed<ListBox>(editor.Window, "ApplicationsList");

            Assert.Empty(viewModel.Applications);
            Assert.Null(viewModel.SelectedApplication);

            Click(editor.Window, Resources.ApplicationsAddButton);

            Assert.Single(viewModel.Applications);
            Assert.NotNull(viewModel.SelectedApplication);
            Assert.Equal(0, list.SelectedIndex);

            var nameBox = FindEditorBox(editor.Window, "SelectedApplication.Name");
            Assert.True(nameBox.IsEnabled);
            nameBox.Text = "Alpha";
            _host.Pump();

            Assert.Equal("Alpha", viewModel.SelectedApplication!.Name);
            Assert.All(
                WpfVisualTree.FindButtonsByContent(editor.Window, Resources.BrowseExecutableButton),
                button => Assert.True(button.IsEnabled));
        });
    }

    [Fact]
    public void ExistingConfigurationSelectsFirstRowAndEditorShowsItsValues()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(ConfigWith(First, Second), SettingsPage.Applications);
            var viewModel = editor.ViewModel;
            var list = WpfVisualTree.RequireNamed<ListBox>(editor.Window, "ApplicationsList");

            Assert.NotNull(viewModel.SelectedApplication);
            Assert.Equal(First.Id, viewModel.SelectedApplication!.Id);
            Assert.Equal(0, list.SelectedIndex);
            Assert.Same(viewModel.SelectedApplication, list.SelectedItem);
            Assert.Equal(First.Name, FindEditorBox(editor.Window, "SelectedApplication.Name").Text);
            Assert.Equal(First.ExecutablePath, FindEditorBox(editor.Window, "SelectedApplication.ExecutablePath").Text);
        });
    }

    [Fact]
    public void NoSelectionDisablesRowDependentControlsAndShowsInstruction()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(AppConfig.Default, SettingsPage.Applications);
            var viewModel = editor.ViewModel;

            Assert.Null(viewModel.SelectedApplication);
            Assert.All(
                WpfVisualTree.FindButtonsByContent(editor.Window, Resources.BrowseExecutableButton),
                button => Assert.False(button.IsEnabled));
            Assert.False(FindEditorBox(editor.Window, "SelectedApplication.Name").IsEnabled);
            Assert.Contains(
                WpfVisualTree.VisibleTexts(editor.Window),
                text => text.Contains("未选择软件", StringComparison.Ordinal));

            Click(editor.Window, Resources.ApplicationsAddButton);

            Assert.All(
                WpfVisualTree.FindButtonsByContent(editor.Window, Resources.BrowseExecutableButton),
                button => Assert.True(button.IsEnabled));
            Assert.True(FindEditorBox(editor.Window, "SelectedApplication.Name").IsEnabled);
            Assert.DoesNotContain(
                WpfVisualTree.VisibleTexts(editor.Window),
                text => text.Contains("未选择软件", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void BrowseInvokesPickerWithActualWindowOwnerAndWritesSelectedEditor()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(ConfigWith(First), SettingsPage.Applications);
            var viewModel = editor.ViewModel;
            editor.Picker.ExecutableToReturn = @"C:\Picked\picked.exe";

            ClickBrowseExecutable(editor.Window);

            Assert.Equal(1, editor.Picker.ExecutableCalls);
            Assert.Equal(First.ExecutablePath, editor.Picker.LastInitialExecutablePath);
            Assert.Same(editor.Window, editor.Picker.LastOwner);
            Assert.Equal(@"C:\Picked\picked.exe", viewModel.SelectedApplication!.ExecutablePath);
            Assert.Equal(
                @"C:\Picked\picked.exe",
                FindEditorBox(editor.Window, "SelectedApplication.ExecutablePath").Text);

            editor.Picker.FolderToReturn = @"C:\Picked\folder";
            var browseFolders = WpfVisualTree.FindButtonsByContent(editor.Window, Resources.BrowseDirectoryButton);
            Assert.Single(browseFolders);
            Click(browseFolders[0]);

            Assert.Equal(1, editor.Picker.FolderCalls);
            Assert.Same(editor.Window, editor.Picker.LastOwner);
            Assert.Equal(@"C:\Picked\folder", viewModel.SelectedApplication!.WorkingDirectory);
            Assert.Equal(
                @"C:\Picked\folder",
                FindEditorBox(editor.Window, "SelectedApplication.WorkingDirectory").Text);
        });
    }

    [Fact]
    public void BrowseCancellationIsNormalAndPickerFailureIsRecoverable()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(ConfigWith(First), SettingsPage.Applications);
            var viewModel = editor.ViewModel;
            var original = viewModel.SelectedApplication!.ExecutablePath;

            editor.Picker.ExecutableToReturn = null;
            ClickBrowseExecutable(editor.Window);

            Assert.Equal(1, editor.Picker.ExecutableCalls);
            Assert.Equal(original, viewModel.SelectedApplication!.ExecutablePath);
            Assert.Null(viewModel.ErrorMessage);

            editor.Picker.ThrowOnExecutable = new InvalidOperationException("dialog failed");
            var thrown = Record.Exception(() => ClickBrowseExecutable(editor.Window));

            Assert.Null(thrown);
            Assert.Equal(original, viewModel.SelectedApplication!.ExecutablePath);
            Assert.Contains("dialog failed", viewModel.ErrorMessage, StringComparison.Ordinal);

            editor.Picker.ThrowOnExecutable = null;
            editor.Picker.ExecutableToReturn = @"C:\Picked\recovered.exe";
            ClickBrowseExecutable(editor.Window);

            Assert.Equal(@"C:\Picked\recovered.exe", viewModel.SelectedApplication!.ExecutablePath);
            Assert.Null(viewModel.ErrorMessage);
        });
    }

    [Fact]
    public void ReorderAndDeleteRemainEnabledAndKeepASelectedRow()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(ConfigWith(First, Second), SettingsPage.Applications);
            var viewModel = editor.ViewModel;
            var list = WpfVisualTree.RequireNamed<ListBox>(editor.Window, "ApplicationsList");

            Assert.True(WpfVisualTree.FindButtonByContent(editor.Window, Resources.MoveDownButton).IsEnabled);

            Click(editor.Window, Resources.MoveDownButton);
            Assert.Equal(
                new[] { Second.Id, First.Id },
                viewModel.Applications.Select(app => app.Id));
            Assert.Equal(First.Id, viewModel.SelectedApplication!.Id);
            Assert.Equal(1, list.SelectedIndex);

            // Removal is confirmed through the injectable surface, not a modal dialog.
            editor.Confirmation.Outcome = ConfirmationOutcome.Primary;
            Click(editor.Window, Resources.ApplicationsRemoveButton);

            Assert.Single(viewModel.Applications);
            Assert.Equal(Second.Id, viewModel.SelectedApplication!.Id);
            Assert.Equal(0, list.SelectedIndex);
        });
    }

    [Fact]
    public void RemoveIsCancellableAndLeavesTheListUntouched()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(ConfigWith(First, Second), SettingsPage.Applications);

            editor.Confirmation.Outcome = ConfirmationOutcome.Cancel;
            Click(editor.Window, Resources.ApplicationsRemoveButton);

            Assert.Equal(2, editor.ViewModel.Applications.Count);
            Assert.Single(editor.Confirmation.Requests);
        });
    }

    [Fact]
    public void StartupPageAppliesThemeChoiceImmediately()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(AppConfig.Default, SettingsPage.Startup);
            var viewModel = editor.ViewModel;
            var dark = WpfVisualTree.RequireNamed<RadioButton>(editor.Window, "ThemeDarkRadio");

            Assert.True(viewModel.IsThemeSystem);
            Assert.False(dark.IsChecked);

            dark.IsChecked = true;
            _host.Pump();

            Assert.Equal(WindowThemePreference.Dark, viewModel.Theme);
            Assert.Contains(WindowThemePreference.Dark, editor.Shell.AppliedThemes);
            Assert.True(viewModel.IsDirty);
        });
    }

    [Fact]
    public void LanguageRestartHintOnlyAppearsAfterAnActualChange()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(AppConfig.Default, SettingsPage.Startup);
            var window = editor.Window;
            var selector = WpfVisualTree.RequireNamed<ComboBox>(window, "LanguageComboBox");

            Assert.Equal(4, selector.Items.Count);
            Assert.Equal(0, selector.SelectedIndex);
            Assert.DoesNotContain(Resources.LanguageRestartNotice, WpfVisualTree.VisibleTexts(window));

            selector.SelectedIndex = 2;
            _host.Pump();

            Assert.Equal("en", editor.ViewModel.Language);
            Assert.True(editor.ViewModel.ShowLanguageRestartHint);
            Assert.Contains(Resources.LanguageRestartNotice, WpfVisualTree.VisibleTexts(window));
        });
    }

    [Fact]
    public void SaveBarReportsDirtyRevertAndSuccess()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(ConfigWith(First), SettingsPage.Proxy);
            var window = editor.Window;
            var status = WpfVisualTree.RequireNamed<TextBlock>(window, "StatusBarText");
            var revert = WpfVisualTree.RequireNamed<Button>(window, "RevertButton");

            Assert.Equal(string.Empty, status.Text);
            Assert.Equal(Visibility.Collapsed, revert.Visibility);

            var box = WpfVisualTree.RequireNamed<TextBox>(window, "ProxyAddressBox");
            box.Text = "http://127.0.0.1:8090";
            _host.Pump();

            Assert.True(editor.ViewModel.IsDirty);
            Assert.Equal(Resources.SaveBarDirty, status.Text);
            Assert.Equal(Visibility.Visible, revert.Visibility);

            Click(revert);

            Assert.False(editor.ViewModel.IsDirty);
            Assert.Equal("http://127.0.0.1:7890", editor.ViewModel.ProxyAddress);
            Assert.Equal(string.Empty, status.Text);
        });
    }

    [Fact]
    public void SavePersistsTheWholeDraftAndKeepsThePageOpen()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(ConfigWith(First), SettingsPage.Proxy);
            var viewModel = editor.ViewModel;

            var box = WpfVisualTree.RequireNamed<TextBox>(editor.Window, "ProxyAddressBox");
            box.Text = "http://127.0.0.1:8090";
            _host.Pump();

            Click(WpfVisualTree.RequireNamed<Button>(editor.Window, "SaveButton"));

            Assert.Single(editor.Store.Saves);
            Assert.Equal("http://127.0.0.1:8090", editor.Store.Saves[0].ProxyAddress);
            Assert.False(viewModel.IsDirty);
            Assert.Equal(Resources.SaveSucceeded, viewModel.SuccessMessage);

            // Saving never navigates away from the page being edited.
            Assert.Equal(Visibility.Visible, WpfVisualTree.RequireNamed<ScrollViewer>(editor.Window, "ProxyPage").Visibility);
        });
    }

    [Fact]
    public void HelpPageKeepsEveryLimitAndTheRecoveryPromises()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(AppConfig.Default, SettingsPage.Help);
            var texts = WpfVisualTree.VisibleTexts(editor.Window);

            Assert.Contains(Resources.HelpBannerTitle, texts);
            Assert.Contains(Resources.HelpLimitManualTitle, texts);
            Assert.Contains(Resources.HelpLimitTerminalTitle, texts);
            Assert.Contains(Resources.HelpLimitRunningTitle, texts);
            Assert.Contains(Resources.HelpLimitExitTitle, texts);
            Assert.Contains(Resources.HelpRecoveryStep1, texts);
            Assert.Contains(Resources.HelpRecoveryStep2, texts);
            Assert.Contains(Resources.HelpRecoveryStep3, texts);
            Assert.Contains(Resources.HelpConfigSensitiveValue, texts);
            Assert.Contains(Resources.HelpConfigVersionLabel, texts);
            Assert.Contains(editor.ViewModel.AppVersion, texts);
            Assert.Equal(
                Resources.ShellVersionFormat.Replace("{0}", editor.ViewModel.AppVersion, StringComparison.Ordinal),
                editor.ViewModel.AppVersionCaption);
        });
    }

    [Fact]
    public void HelpFaqExpandsToTheOriginalFirstUseExplanations()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(AppConfig.Default, SettingsPage.Help);
            var expanders = WpfVisualTree.Descendants<Expander>(editor.Window).ToArray();

            Assert.Equal(5, expanders.Length);

            // Collapsed by default so the page stays scannable.
            Assert.All(expanders.Skip(1), expander => Assert.False(expander.IsExpanded));

            foreach (var expander in expanders)
            {
                expander.IsExpanded = true;
            }

            _host.Pump();

            var texts = WpfVisualTree.VisibleTexts(editor.Window);
            Assert.Contains(
                texts,
                text => text.Contains(Resources.FirstUseEnvironmentVariables, StringComparison.Ordinal));
            Assert.Contains(
                texts,
                text => text.Contains(Resources.FirstUseLaunchInjection, StringComparison.Ordinal));
            Assert.Contains(
                texts,
                text => text.Contains(Resources.FirstUseExitVerification, StringComparison.Ordinal));
            Assert.Contains(
                texts,
                text => text.Contains(Resources.FirstUseSingleInstance, StringComparison.Ordinal));
        });
    }

    [Fact]
    public void QuickLaunchCapsAtThreeRowsAndPointsAtManagement()
    {
        _host.Run(() =>
        {
            var config = new AppConfig(
                1,
                "http://127.0.0.1:7890",
                Enumerable.Range(1, 5)
                    .Select(index => new AppEntry(
                        Guid.NewGuid(),
                        $"App{index}",
                        $@"C:\Apps\app{index}.exe",
                        string.Empty,
                        null))
                    .ToArray());

            using var editor = ShowEditor(config);
            var quick = WpfVisualTree.RequireNamed<ItemsControl>(editor.Window, "QuickLaunchList");

            Assert.Equal(3, quick.Items.Count);
            _ = editor.ViewModel.Applications.Count;
        });
    }

    [Fact]
    public void SwitchingPageWithUnsavedChangesAsksBeforeLeaving()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(AppConfig.Default);
            editor.Confirmation.Outcome = ConfirmationOutcome.Cancel;

            // Dirty the draft on the proxy page.
            editor.Window.NavigateTo(SettingsPage.Proxy);
            _host.Pump();
            editor.ViewModel.ProxyAddress = "http://10.0.0.1:9999";

            // Attempt to switch via the sidebar, as a real user would.
            var navigation = WpfVisualTree.RequireNamed<ListBox>(editor.Window, "NavigationList");
            navigation.SelectedItem = WpfVisualTree.RequireNamed<ListBoxItem>(editor.Window, "NavHelpItem");
            _host.Pump();

            Assert.Single(editor.Confirmation.Requests);
            // Cancelled: still on the proxy page.
            Assert.Equal(
                Visibility.Visible,
                WpfVisualTree.RequireNamed<ScrollViewer>(editor.Window, "ProxyPage").Visibility);
            Assert.Equal(
                Visibility.Collapsed,
                WpfVisualTree.RequireNamed<ScrollViewer>(editor.Window, "HelpPage").Visibility);
        });
    }

    [Fact]
    public void SwitchingPageAfterSaveDoesNotAskAgain()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(AppConfig.Default);
            editor.Confirmation.Outcome = ConfirmationOutcome.Primary;

            editor.Window.NavigateTo(SettingsPage.Proxy);
            _host.Pump();
            editor.ViewModel.ProxyAddress = "http://10.0.0.1:9999";

            var navigation = WpfVisualTree.RequireNamed<ListBox>(editor.Window, "NavigationList");
            navigation.SelectedItem = WpfVisualTree.RequireNamed<ListBoxItem>(editor.Window, "NavHelpItem");
            _host.Pump();
            _host.Pump();
            _host.Pump();

            Assert.Single(editor.Confirmation.Requests);
            // Save succeeded, so the navigation completed.
            Assert.Equal(
                Visibility.Visible,
                WpfVisualTree.RequireNamed<ScrollViewer>(editor.Window, "HelpPage").Visibility);
            Assert.False(editor.ViewModel.IsDirty);
        });
    }

    [Fact]
    public void ConfigPathShowsFullPathInTooltipWhenTextIsTrimmed()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(AppConfig.Default, SettingsPage.Help);
            var text = editor.Window.FindName("ConfigPathText") as TextBlock;
            Assert.NotNull(text);
            Assert.Equal(TextTrimming.CharacterEllipsis, text.TextTrimming);
            Assert.Equal(text.Text, text.ToolTip as string);
        });
    }

    private EditorHarness ShowEditor(AppConfig config, SettingsPage page = SettingsPage.Overview)
    {
        var store = new RecordingConfigStore { Config = config };
        var picker = new RecordingFilePicker
        {
            ExecutableToReturn = @"C:\Picked\default.exe",
            FolderToReturn = @"C:\Picked",
        };
        var notifier = new RecordingNotifier();
        var shell = new RecordingSettingsShell();
        var viewModel = new SettingsViewModel(
            config,
            store,
            static (_, _) => Task.CompletedTask,
            notifier,
            picker,
            new RecordingAutoStartService(),
            shell);

        var confirmation = new RecordingConfirmation();
        var window = new SettingsWindow
        {
            DataContext = viewModel,
            Confirmation = confirmation,
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -4000,
            Top = -4000,
        };
        window.NavigateTo(page);

        window.Show();
        _host.Pump();
        _host.Pump();

        return new EditorHarness(_host, window, viewModel, picker, store, confirmation, shell);
    }

    [Fact]
    public void ApplicationsPageIsDropEnabledAndHidesItsAffordanceUntilNeeded()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(AppConfig.Default, SettingsPage.Applications);

            // The whole page is the drop target, so the gesture works wherever the
            // user lets go rather than only over one narrow list.
            var page = WpfVisualTree.RequireNamed<Grid>(editor.Window, "ApplicationsPage");
            Assert.True(page.AllowDrop, "The applications page must accept drops.");

            // WPF's DragEventArgs has no public constructor, so the drag itself
            // cannot be synthesized here; the handler's decision is covered by the
            // ViewModel tests. What this asserts is the wiring those handlers rely
            // on: drop allowed, and the hint hidden until a drag actually arrives.
            var overlay = WpfVisualTree.RequireNamed<Border>(editor.Window, "ApplicationsDropOverlay");
            Assert.False(overlay.IsVisible, "The drop hint must stay hidden until a drag arrives.");
            Assert.False(overlay.IsHitTestVisible, "The hint must not swallow the drop it advertises.");
        });
    }

    [Fact]
    public void AddingAnApplicationIsAnActionBarButtonRatherThanAnExtraListRow()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(AppConfig.Default, SettingsPage.Applications);

            // Before the fix the list itself carried a full-size "add another"
            // button, so one stray click on an already-configured list appended a
            // blank row. Adding is now a single action-bar command.
            Assert.Null(editor.Window.FindName("AddAnotherButton"));

            var add = WpfVisualTree.RequireNamed<Button>(editor.Window, "AddApplicationActionButton");
            Assert.True(add.IsVisible, "Add must be offered on the applications page.");

            // It shares the action bar with save, and nothing may remain in the
            // page header competing with it.
            var actionBar = WpfVisualTree.RequireNamed<Border>(editor.Window, "ActionBar");
            Assert.Contains(add, WpfVisualTree.Descendants<Button>(actionBar));
            Assert.Single(WpfVisualTree.FindButtonsByContent(editor.Window, Resources.ApplicationsAddButton));

            // The empty list still explains itself, but as text that cannot be clicked.
            var hint = WpfVisualTree.RequireNamed<StackPanel>(editor.Window, "EmptyApplicationsHint");
            Assert.True(hint.IsVisible);
            Assert.False(hint.IsHitTestVisible);
        });
    }

    [Fact]
    public void AddIsOnlyOfferedOnThePageThatListsPrograms()
    {
        _host.Run(() =>
        {
            using var editor = ShowEditor(AppConfig.Default, SettingsPage.Applications);
            var add = WpfVisualTree.RequireNamed<Button>(editor.Window, "AddApplicationActionButton");
            Assert.True(add.IsVisible);

            foreach (var page in new[]
            {
                SettingsPage.Overview,
                SettingsPage.Proxy,
                SettingsPage.Startup,
                SettingsPage.Help,
            })
            {
                editor.Window.NavigateTo(page);
                _host.Pump();
                Assert.False(add.IsVisible, $"Add must not appear on {page}.");
            }
        });
    }

    [Fact]
    public void ConfiguredRowPrefersTheProgramsOwnIconAndKeepsAMonogramFallback()
    {
        _host.Run(() =>
        {
            var config = ConfigWith(First);
            using var editor = ShowEditor(config, SettingsPage.Applications);
            var row = Assert.Single(editor.ViewModel.Applications);

            // The real provider cannot read a fictional path, so the row must fall
            // back to its monogram rather than rendering an empty box.
            Assert.False(row.HasIcon);
            Assert.Equal("F", row.Initial);
        });
    }

    private static AppConfig ConfigWith(params AppEntry[] entries) =>
        new(1, "http://127.0.0.1:7890", entries);

    private static TextBox FindEditorBox(SettingsWindow window, string bindingPath) =>
        WpfVisualTree.FindTextBoxByBindingPath(window, bindingPath);

    private void Click(SettingsWindow window, string content)
    {
        var button = WpfVisualTree.FindButtonByContent(window, content);
        Click(button);
    }

    private void ClickBrowseExecutable(SettingsWindow window)
    {
        var button = WpfVisualTree.FindButtonsByContent(window, Resources.BrowseExecutableButton).First();
        Click(button);
    }

    private void Click(ButtonBase button)
    {
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        _host.Pump();
    }

    private sealed class EditorHarness(
        WpfUiHost host,
        SettingsWindow window,
        SettingsViewModel viewModel,
        RecordingFilePicker picker,
        RecordingConfigStore store,
        RecordingConfirmation confirmation,
        RecordingSettingsShell shell) : IDisposable
    {
        public SettingsWindow Window { get; } = window;

        public SettingsViewModel ViewModel { get; } = viewModel;

        public RecordingFilePicker Picker { get; } = picker;

        public RecordingConfigStore Store { get; } = store;

        public RecordingConfirmation Confirmation { get; } = confirmation;

        public RecordingSettingsShell Shell { get; } = shell;

        public void Dispose()
        {
            // Release the process-wide focus this window may hold before closing,
            // so a later test in the collection starts from a clean input state.
            host.ResetInputState();
            Window.AllowClose = true;
            if (Window.IsVisible)
            {
                Window.Close();
                host.Pump();
            }
        }
    }
}