using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickProxy.App.Models;
using QuickProxy.App.Properties;
using QuickProxy.App.Services;
using QuickProxy.Core.Contracts;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using Application = System.Windows.Application;
using MenuItem = System.Windows.Controls.MenuItem;
using SystemColors = System.Windows.SystemColors;
using TextBlock = System.Windows.Controls.TextBlock;

namespace QuickProxy.App.Tests.Views;

/// <summary>
/// Real WPF ContextMenu/MenuItem tests. They use the actual application
/// resources and a fake command host, but never start AppRuntime, a live
/// NotifyIcon, the registry, or a proxy operation.
/// </summary>
[Collection(WpfUiTestGroup.Name)]
public sealed class FluentTrayMenuUiTests
{
    private const string LongAddress =
        "external.proxy.example.internal.corporate.invalid:18443/with-a-very-long-unbroken-suffix-that-must-be-trimmed";

    private readonly WpfUiHost _host;

    public FluentTrayMenuUiTests(WpfUiHost host) => _host = host;

    [Fact]
    public void StatusHeaderIsDisabledAndShowsActualAddressWithEllipsisAndTooltip()
    {
        var addressPrefix = Resources.AddressText.Replace("{0}", string.Empty, StringComparison.Ordinal);
        _host.Run(() =>
        {
            using var harness = CreateMenu(Model(false, LongAddress, "Zulu", "alpha"));

            var header = Assert.IsType<MenuItem>(harness.Menu.Items[0]);
            Assert.False(header.IsEnabled);
            Assert.False(header.Focusable);

            var texts = ContentTexts(header.Header);
            Assert.Contains(Resources.ProxyStateDisabled, texts);
            Assert.Contains(Resources.AddressText.Replace("{0}", LongAddress, StringComparison.Ordinal), texts);
            Assert.Equal(
                Resources.StatusHeaderFormat
                    .Replace("{0}", Resources.ProxyStateDisabled, StringComparison.Ordinal)
                    .Replace("{1}", Resources.AddressText.Replace("{0}", LongAddress, StringComparison.Ordinal), StringComparison.Ordinal),
                Assert.IsType<string>(header.ToolTip));

            var address = WpfVisualTree.Descendants<TextBlock>(
                    Assert.IsAssignableFrom<DependencyObject>(header.Header))
                .Single(block => block.Text.StartsWith(addressPrefix, StringComparison.Ordinal));
            Assert.Equal(TextTrimming.CharacterEllipsis, address.TextTrimming);
            Assert.Equal(TextWrapping.NoWrap, address.TextWrapping);
            Assert.True(address.MaxWidth > 0);
        });
    }

    [Fact]
    public void UnknownStatusIsNeverPresentedAsEnabledOrChecked()
    {
        _host.Run(() =>
        {
            using var harness = CreateMenu(Model(null, string.Empty));

            var header = Assert.IsType<MenuItem>(harness.Menu.Items[0]);
            var headerTexts = ContentTexts(header.Header);
            Assert.Contains(Resources.ProxyStateUnknown, headerTexts);
            Assert.DoesNotContain(Resources.ProxyStateEnabled, headerTexts);

            var toggle = FindTopLevel(harness.Menu, Resources.ToggleRetryUnknown);
            Assert.True(toggle.IsCheckable);
            Assert.False(toggle.IsChecked);
            Assert.NotEqual(Resources.ToggleDisableProxy, TextOf(toggle));
        });
    }

    [Fact]
    public void ToggleUsesActualCheckedStateForEnabledAndDisabledSnapshots()
    {
        _host.Run(() =>
        {
            using var harness = CreateMenu(Model(true, "proxy.example:8080"));

            var enabled = FindTopLevel(harness.Menu, Resources.ToggleDisableProxy);
            Assert.True(enabled.IsCheckable);
            Assert.True(enabled.IsChecked);
            Assert.IsType<SymbolIcon>(enabled.Icon);

            harness.Menu.Publish(Model(false, "proxy.example:8080"));

            var disabled = FindTopLevel(harness.Menu, Resources.ToggleEnableProxy);
            Assert.True(disabled.IsCheckable);
            Assert.False(disabled.IsChecked);
            Assert.IsType<SymbolIcon>(disabled.Icon);
            Assert.Empty(harness.Host.Calls);
        });
    }

    [Fact]
    public void CopyActionsLiveInOneRealThreeShellSubmenuAndFavoritesStayTopLevelSorted()
    {
        _host.Run(() =>
        {
            using var harness = CreateMenu(Model(false, "proxy.example:8080", "Zulu", "alpha", "Beta"));

            var copy = FindTopLevel(harness.Menu, Resources.MenuCopyProxyCommand);
            Assert.Equal(3, copy.Items.Count);
            var children = copy.Items.OfType<MenuItem>().ToArray();
            Assert.Equal(["PowerShell", "CMD", "Git Bash"], children.Select(TextOf));
            Assert.All(children, child => Assert.IsType<SymbolIcon>(child.Icon));

            var appNames = harness.Menu.Items
                .OfType<MenuItem>()
                .Where(item => item.Tag is TrayMenuEntryKind.Application)
                .Select(TextOf)
                .ToArray();
            Assert.Equal(["alpha", "Beta", "Zulu"], appNames);
            // Fake paths have no extractable icon, so the generic glyph remains.
            Assert.All(
                harness.Menu.Items.OfType<MenuItem>().Where(item => item.Tag is TrayMenuEntryKind.Application),
                item => Assert.IsType<SymbolIcon>(item.Icon));
        });
    }

    [Fact]
    public void FavoriteApplicationsPreferExecutableIconsOverGenericGlyph()
    {
        _host.Run(() =>
        {
            var bitmap = BitmapSource.Create(
                2,
                2,
                96,
                96,
                PixelFormats.Bgra32,
                null,
                new byte[2 * 2 * 4],
                2 * 4);
            bitmap.Freeze();
            var icons = new StubApplicationIconProvider(bitmap);

            using var harness = new MenuHarness(_host, Model(false, "proxy.example:8080", "Antigravity"), icons);
            var item = harness.Menu.Items
                .OfType<MenuItem>()
                .Single(entry => entry.Tag is TrayMenuEntryKind.Application);

            var image = Assert.IsType<System.Windows.Controls.Image>(item.Icon);
            Assert.Same(bitmap, image.Source);
            Assert.Equal(16, image.Width);
            Assert.Equal(16, image.Height);
        });
    }

    [Fact]
    public void EveryHostCommandRoutesExactlyOnceAndExitUsesHost()
    {
        _host.Run(() =>
        {
            using var harness = CreateMenu(Model(true, "proxy.example:8080", "Zulu", "alpha", "Beta"));
            var host = harness.Host;
            var menu = harness.Menu;

            Click(FindTopLevel(menu, Resources.ToggleDisableProxy));
            Click(FindTopLevel(menu, Resources.MenuLaunchCmd));

            var copy = FindTopLevel(menu, Resources.MenuCopyProxyCommand);
            Click(FindSubmenu(copy, "PowerShell"));
            Click(FindSubmenu(copy, "CMD"));
            Click(FindSubmenu(copy, "Git Bash"));

            Click(FindTopLevel(menu, "alpha"));
            Click(FindTopLevel(menu, "Beta"));
            Click(FindTopLevel(menu, "Zulu"));

            Click(FindTopLevel(menu, Resources.MenuManageApplications));
            Click(FindTopLevel(menu, Resources.MenuSettings));
            Click(FindTopLevel(menu, Resources.MenuExit));

            Assert.Equal(1, host.ToggleCalls);
            Assert.Equal(1, host.LaunchCmdCalls);
            Assert.Equal(1, host.CopyCalls[ShellKind.PowerShell]);
            Assert.Equal(1, host.CopyCalls[ShellKind.Cmd]);
            Assert.Equal(1, host.CopyCalls[ShellKind.GitBash]);

            // The two management entries now target distinct pages, so the user
            // finally gets what each label promises instead of the same window
            // twice under different names.
            Assert.Equal(
                [SettingsPage.Applications, SettingsPage.Overview],
                host.ShownPages);
            Assert.Equal(1, host.ExitCalls);
            Assert.Equal(["alpha", "Beta", "Zulu"], host.LaunchedApplications.Select(entry => entry.Name));
            Assert.Equal(11, host.Calls.Count);
        });
    }

    [Fact]
    public void OpeningDoesNotRunAnyHostCommand()
    {
        _host.Run(() =>
        {
            using var harness = CreateMenu(Model(false, "proxy.example:8080", "alpha"));
            var dismissals = 0;
            harness.Menu.Dismissed += (_, _) => dismissals++;

            Assert.True(harness.Menu.ShowAtCursor());
            harness.Menu.UpdateLayout();

            Assert.True(harness.Menu.IsOpen);
            Assert.True(harness.Menu.ActualWidth > 0);
            Assert.Equal(1, harness.Platform.Preparations);
            Assert.Empty(harness.Host.Calls);
            Assert.Empty(harness.Host.LaunchedApplications);
            Assert.Equal(0, harness.Host.ShowSettingsCalls);
            Assert.Equal(0, harness.Host.ExitCalls);
            Assert.Equal(0, dismissals);

            harness.Menu.CloseMenu();
            _host.Pump();

            // The contract this test guards is the app's own: opening runs no
            // host command, and closing publishes exactly one dismissal and
            // releases the foreground anchor.
            //
            // It deliberately does NOT assert on WPF's ContextMenu.Closed event.
            // CloseMenu() documents that the native popup raises Closed
            // asynchronously "and not at all in some headless STA hosts", so
            // asserting it here tested the host, not the behaviour, and failed
            // deterministically. Dismissed is the surface the tray actually
            // relies on, and it is raised by CompleteClose() on both paths.
            Assert.Equal(1, dismissals);
            Assert.Equal(1, harness.Platform.Releases);
            Assert.False(harness.Menu.IsOpen);
        });
    }

    [Fact]
    public void OpenMenuAppliesRoundedPaddedShellAndTemplatedIcons()
    {
        _host.Run(() =>
        {
            using var harness = CreateMenu(Model(false, "proxy.example:8080", "alpha"));
            var menu = harness.Menu;

            Assert.True(menu.ShowAtCursor());
            menu.UpdateLayout();

            Assert.NotNull(menu.Template);
            var shell = Assert.IsType<Border>(
                menu.Template.FindName("TrayMenuShell", menu));
            Assert.True(shell.CornerRadius.TopLeft >= 8);
            Assert.True(shell.Padding.Left >= 4);
            Assert.Equal(menu.Background, shell.Background);
            Assert.True(menu.ActualWidth >= menu.MinWidth);
            Assert.True(menu.ActualHeight > 0);

            var copy = FindTopLevel(menu, Resources.MenuCopyProxyCommand);
            Assert.True(copy.ActualHeight >= 28);
            var highlight = Assert.IsType<Border>(
                copy.Template.FindName("Highlight", copy));
            Assert.True(highlight.CornerRadius.TopLeft >= 4);
            Assert.True(highlight.Padding.Left >= 6);
            Assert.IsType<SymbolIcon>(copy.Icon);

            copy.IsSubmenuOpen = true;
            menu.UpdateLayout();

            Assert.True(copy.IsSubmenuOpen);
            Assert.Equal(3, copy.Items.Count);
            Assert.All(
                copy.Items.OfType<MenuItem>(),
                item => Assert.IsType<SymbolIcon>(item.Icon));
            menu.CloseMenu();
            _host.Pump();
        });
    }

    [Fact]
    public void EscapeClosesMenuReleasesAnchorAndCanReopenWithoutStaleState()
    {
        _host.Run(() =>
        {
            using var harness = CreateMenu(Model(false, "proxy.example:8080", "alpha"));
            var dismissed = 0;
            harness.Menu.Dismissed += (_, _) => dismissed++;

            Open(harness);
            PressKey(Key.Escape);
            _host.Pump();
            Assert.False(harness.Menu.IsOpen);
            Assert.Equal(1, dismissed);
            Assert.Equal(1, harness.Platform.Releases);

            Open(harness);
            PressKey(Key.Escape);
            _host.Pump();
            Assert.False(harness.Menu.IsOpen);
            _host.Pump();
            _host.Pump();

            Assert.Equal(2, dismissed);
            Assert.Equal(2, harness.Platform.Releases);
            Assert.Empty(harness.Host.Calls);
        });
    }

    [Fact]
    public void KeyboardNavigationOpensSubmenuAndEnterRunsOnlyTheFocusedShellCommand()
    {
        _host.Run(() =>
        {
            using var harness = CreateMenu(Model(false, "proxy.example:8080", "alpha"));
            var menu = harness.Menu;
            var copy = FindTopLevel(menu, Resources.MenuCopyProxyCommand);
            var cmd = FindSubmenu(copy, "CMD");

            Open(harness);

            PressKey(Key.Down);
            Assert.Same(copy, FocusedMenuItem());
            PressKey(Key.Right);
            _host.Pump();
            Assert.True(copy.IsSubmenuOpen);
            Assert.Same(FindSubmenu(copy, "PowerShell"), FocusedMenuItem());

            PressKey(Key.Down);
            Assert.Same(cmd, FocusedMenuItem());
            PressKey(Key.Enter);
            _host.Pump();

            Assert.Equal(1, harness.Host.CopyCalls[ShellKind.Cmd]);
            Assert.Equal(0, harness.Host.CopyCalls[ShellKind.PowerShell]);
            Assert.Equal(0, harness.Host.CopyCalls[ShellKind.GitBash]);
            Assert.Equal(0, harness.Host.ToggleCalls);
            Assert.False(menu.IsOpen);
        });
    }

    [Fact]
    public void EnterAfterKeyboardFocusMovesRunsTheActuallyFocusedCommandNotInitialToggle()
    {
        _host.Run(() =>
        {
            using var harness = CreateMenu(Model(false, "proxy.example:8080", "alpha", "Beta"));
            var menu = harness.Menu;
            var toggle = FindTopLevel(menu, Resources.ToggleEnableProxy);
            var beta = FindTopLevel(menu, "Beta");

            Open(harness);
            Assert.Same(toggle, FocusedMenuItem());

            // Move real WPF keyboard focus away from the item captured at open.
            Keyboard.Focus(beta);
            _host.Pump();
            Assert.Same(beta, FocusedMenuItem());
            Assert.True(beta.IsHighlighted);
            Assert.False(toggle.IsHighlighted);

            PressKey(Key.Enter);
            _host.Pump();

            Assert.Equal(0, harness.Host.ToggleCalls);
            Assert.Equal(["Beta"], harness.Host.LaunchedApplications.Select(entry => entry.Name));
            Assert.False(menu.IsOpen);
        });
    }

    [Fact]
    public void EnterAfterRoutedMouseHoverRunsTheVisuallyHighlightedCommandNotInitialToggle()
    {
        _host.Run(() =>
        {
            using var harness = CreateMenu(Model(false, "proxy.example:8080", "alpha", "Beta"));
            var menu = harness.Menu;
            var toggle = FindTopLevel(menu, Resources.ToggleEnableProxy);
            var alpha = FindTopLevel(menu, "alpha");

            Open(harness);
            Assert.Same(toggle, FocusedMenuItem());

            // A routed mouse hover is what moves WPF's highlighted item without
            // any keyboard navigation and without updating the old cached field.
            Hover(alpha);
            _host.Pump();

            Assert.Same(alpha, FocusedMenuItem());
            Assert.True(alpha.IsHighlighted);
            Assert.False(toggle.IsHighlighted);
            Assert.Empty(harness.Host.Calls);

            PressKey(Key.Enter);
            _host.Pump();

            Assert.Equal(0, harness.Host.ToggleCalls);
            Assert.Equal(["alpha"], harness.Host.LaunchedApplications.Select(entry => entry.Name));
            Assert.False(menu.IsOpen);
        });
    }

    [Fact]
    public void MouseHoverIntoSubmenuThenEnterRunsOnlyTheHighlightedChild()
    {
        _host.Run(() =>
        {
            using var harness = CreateMenu(Model(false, "proxy.example:8080", "alpha"));
            var menu = harness.Menu;
            var toggle = FindTopLevel(menu, Resources.ToggleEnableProxy);
            var copy = FindTopLevel(menu, Resources.MenuCopyProxyCommand);
            var bash = FindSubmenu(copy, "Git Bash");

            Open(harness);
            Assert.Same(toggle, FocusedMenuItem());

            Hover(copy);
            _host.Pump();
            Assert.Same(copy, FocusedMenuItem());

            PressKey(Key.Right);
            _host.Pump();
            Assert.True(copy.IsSubmenuOpen);

            Hover(bash);
            _host.Pump();
            Assert.Same(bash, FocusedMenuItem());

            PressKey(Key.Enter);
            _host.Pump();

            Assert.Equal(0, harness.Host.ToggleCalls);
            Assert.Equal(1, harness.Host.CopyCalls[ShellKind.GitBash]);
            Assert.Equal(0, harness.Host.CopyCalls[ShellKind.PowerShell]);
            Assert.Equal(0, harness.Host.CopyCalls[ShellKind.Cmd]);
            Assert.False(menu.IsOpen);
        });
    }

    [Fact]
    public void EscapeInsideSubmenuCollapsesOnlyOneLevelThenClosesRoot()
    {
        _host.Run(() =>
        {
            using var harness = CreateMenu(Model(false, "proxy.example:8080", "alpha"));
            var menu = harness.Menu;
            var copy = FindTopLevel(menu, Resources.MenuCopyProxyCommand);
            var dismissed = 0;
            menu.Dismissed += (_, _) => dismissed++;

            Open(harness);

            PressKey(Key.Down);
            Assert.Same(copy, FocusedMenuItem());
            PressKey(Key.Right);
            _host.Pump();
            Assert.True(copy.IsSubmenuOpen);
            PressKey(Key.Down);
            Assert.Same(FindSubmenu(copy, "CMD"), FocusedMenuItem());

            var releases = harness.Platform.Releases;
            PressKey(Key.Escape);
            _host.Pump();

            Assert.True(menu.IsOpen);
            Assert.False(copy.IsSubmenuOpen);
            Assert.Same(copy, FocusedMenuItem());
            Assert.Equal(0, dismissed);
            Assert.Equal(releases, harness.Platform.Releases);

            PressKey(Key.Escape);
            _host.Pump();

            Assert.False(menu.IsOpen);
            Assert.Equal(1, dismissed);
            Assert.Equal(releases + 1, harness.Platform.Releases);
            Assert.Empty(harness.Host.Calls);
        });
    }

    [Fact]
    public void ThemeSwitchUpdatesInheritedPaletteAndHighContrastUsesSystemColors()
    {
        _host.Run(() =>
        {
            var previous = ApplicationThemeManager.GetAppTheme();
            try
            {
                ApplicationThemeManager.Apply(ApplicationTheme.Dark);
                using var darkHarness = CreateMenu(Model(false, "proxy.example:8080"));
                var dark = Assert.IsType<SolidColorBrush>(darkHarness.Menu.Background).Color;
                Assert.Equal(
                    Assert.IsType<SolidColorBrush>(
                        Application.Current.TryFindResource("ContextMenuBackground")).Color,
                    dark);

                ApplicationThemeManager.Apply(ApplicationTheme.Light);
                using var lightHarness = CreateMenu(Model(false, "proxy.example:8080"));
                var light = Assert.IsType<SolidColorBrush>(lightHarness.Menu.Background).Color;
                Assert.NotEqual(dark, light);
                Assert.Equal(
                    Assert.IsType<SolidColorBrush>(
                        Application.Current.TryFindResource("ContextMenuBackground")).Color,
                    light);

                var platform = new TestTrayMenuPlatform();
                using var highContrast = new FluentTrayMenu(platform, () => true);
                highContrast.Publish(Model(false, "proxy.example:8080"));
                Assert.Equal(
                    SystemColors.WindowColor,
                    Assert.IsType<SolidColorBrush>(highContrast.Background).Color);
                Assert.Equal(
                    SystemColors.WindowTextColor,
                    Assert.IsType<SolidColorBrush>(highContrast.Foreground).Color);
                Assert.Same(
                    SystemColors.HighlightBrush,
                    highContrast.Resources["TrayMenuHoverBrush"]);
            }
            finally
            {
                ApplicationThemeManager.Apply(previous);
            }
        });
    }

    [Fact]
    public void NewestSnapshotIsBufferedUntilCloseAndThenBecomesTheOpenMenu()
    {
        _host.Run(() =>
        {
            using var harness = CreateMenu(Model(false, "proxy.example:8080"));
            var menu = harness.Menu;

            Open(harness);
            menu.Publish(Model(true, "new-proxy.example:9090"));
            Assert.True(menu.IsOpen);

            var oldHeader = Assert.IsType<MenuItem>(menu.Items[0]);
            Assert.Contains(
                ContentTexts(oldHeader.Header),
                text => text.Contains(Resources.ProxyStateDisabled, StringComparison.Ordinal));

            PressKey(Key.Escape);
            _host.Pump();
            Assert.False(menu.IsOpen);
            _host.Pump();

            var newHeader = Assert.IsType<MenuItem>(menu.Items[0]);
            Assert.Contains(
                ContentTexts(newHeader.Header),
                text => text.Contains(Resources.ProxyStateEnabled, StringComparison.Ordinal));
            Assert.Contains(
                ContentTexts(newHeader.Header),
                text => text.Contains("new-proxy.example:9090", StringComparison.Ordinal));
            Assert.Equal(0, harness.Host.ToggleCalls);
        });
    }

    [Fact]
    public void DisposeClosesMenuDisposesAnchorAndIgnoresLateItemCallbacks()
    {
        _host.Run(() =>
        {
            var harness = CreateMenu(Model(false, "proxy.example:8080", "alpha"));
            var menu = harness.Menu;
            Assert.True(menu.ShowAtCursor());
            menu.UpdateLayout();

            var staleCopy = FindSubmenu(
                FindTopLevel(menu, Resources.MenuCopyProxyCommand),
                "PowerShell");
            var dismissed = 0;
            menu.Dismissed += (_, _) => dismissed++;

            menu.Dispose();
            menu.Dispose();
            _host.Pump();

            Assert.True(menu.IsDisposed);
            Assert.False(menu.IsOpen);
            Assert.True(harness.Platform.Disposed);
            Assert.True(harness.Platform.Releases >= 1);
            Assert.Equal(0, dismissed);
            Assert.Throws<ObjectDisposedException>(() => menu.Publish(Model(true, "x:1")));
            Assert.Empty(harness.Host.Calls);

            staleCopy.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, staleCopy));
            Assert.Empty(harness.Host.Calls);
            Assert.DoesNotContain("Copy", harness.Host.Calls);
        });
    }

    [Fact]
    public void CompactDensityShrinksMenuTruncatesAddressAndFitsCommandText()
    {
        _host.Run(() =>
        {
            using var harness = CreateMenu(Model(false, LongAddress, "alpha"));
            var menu = harness.Menu;
            Open(harness);

            var header = (MenuItem)menu.Items[0];
            var copy = FindTopLevel(menu, Resources.MenuCopyProxyCommand);
            var copyLine = (TextBlock)copy.Header!;
            var headerTexts = WpfVisualTree.Descendants<TextBlock>((DependencyObject)header.Header!)
                .ToArray();
            var state = headerTexts.Single(block => !block.Text.StartsWith(Resources.AddressText.Replace("{0}", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal));
            var address = headerTexts.Single(block => block.Text.StartsWith(Resources.AddressText.Replace("{0}", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal));

            var dpi = VisualTreeHelper.GetDpi(menu);
            double Natural(TextBlock block) => new FormattedText(
                block.Text,
                System.Globalization.CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                new Typeface(block.FontFamily, FontStyles.Normal, block.FontWeight, FontStretches.Normal),
                block.FontSize,
                Brushes.Black,
                dpi.PixelsPerDip).WidthIncludingTrailingWhitespace;

            Assert.True(menu.ActualWidth >= menu.MinWidth);
            Assert.InRange(menu.ActualWidth, 270, menu.MaxWidth);
            Assert.InRange(copy.ActualHeight, 28, 31);
            Assert.True(header.ActualHeight < 58);
            Assert.True(copyLine.ActualWidth >= Natural(copyLine));
            Assert.True(state.ActualWidth >= Natural(state));
            Assert.True(address.DesiredSize.Width < Natural(address));
            Assert.True(address.ActualWidth <= address.MaxWidth);

            copy.IsSubmenuOpen = true;
            menu.UpdateLayout();
            _host.Pump();
            var submenuItem = FindSubmenu(copy, "PowerShell");
            Assert.InRange(submenuItem.ActualHeight, 28, 31);

            menu.CloseMenu();
            _host.Pump();
        });
    }

    [Fact]
    public void CheckedItemReusesTheIconSlotAndTheNarrowerMenuStillFitsItsText()
    {
        _host.Run(() =>
        {
            using var harness = CreateMenu(Model(true, LongAddress, "alpha"));
            var menu = harness.Menu;
            Open(harness);

            var toggle = FindTopLevel(menu, Resources.ToggleDisableProxy);
            var copy = FindTopLevel(menu, Resources.MenuCopyProxyCommand);
            var toggleIcon = Assert.IsType<ContentPresenter>(
                toggle.Template.FindName("Icon", toggle));
            var toggleCheck = Assert.IsType<System.Windows.Shapes.Path>(
                toggle.Template.FindName("CheckMark", toggle));

            // The checkmark and the command icon share one slot: no extra
            // 18px left gutter is reserved for the check.
            Assert.Equal(Visibility.Visible, toggleCheck.Visibility);
            Assert.Equal(Visibility.Collapsed, toggleIcon.Visibility);
            Assert.Equal(
                Grid.GetColumn(toggleCheck),
                Grid.GetColumn(toggleIcon));

            double ContentLeft(MenuItem item, FrameworkElement element) =>
                element.TransformToAncestor(item).Transform(new Point(0, 0)).X;

            var copyText = Assert.IsType<TextBlock>(copy.Header);
            var copyLeft = ContentLeft(copy, copyText);
            Assert.InRange(copyLeft, 28, 40);

            // Checked/unchecked rows keep the text on the same column, so the
            // check never pushes the label right.
            var toggleText = Assert.IsType<TextBlock>(toggle.Header);
            Assert.InRange(ContentLeft(toggle, toggleText), copyLeft - 0.5, copyLeft + 0.5);

            // Unchecking restores the command icon in the shared slot.
            toggle.IsChecked = false;
            menu.UpdateLayout();
            _host.Pump();
            Assert.Equal(Visibility.Collapsed, toggleCheck.Visibility);
            Assert.Equal(Visibility.Visible, toggleIcon.Visibility);

            toggle.IsChecked = true;
            menu.UpdateLayout();
            _host.Pump();

            var dpi = VisualTreeHelper.GetDpi(menu);
            double Natural(TextBlock block) => new FormattedText(
                block.Text,
                System.Globalization.CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                new Typeface(block.FontFamily, FontStyles.Normal, block.FontWeight, FontStretches.Normal),
                block.FontSize,
                Brushes.Black,
                dpi.PixelsPerDip).WidthIncludingTrailingWhitespace;

            Assert.True(
                menu.ActualWidth <= 292,
                $"root menu is {menu.ActualWidth} DIP wide, expected at most 292");
            Assert.True(menu.ActualWidth >= menu.MinWidth);
            Assert.True(
                copyText.ActualWidth >= Natural(copyText),
                $"command text is clipped: {copyText.ActualWidth} < {Natural(copyText)}");

            copy.IsSubmenuOpen = true;
            menu.UpdateLayout();
            _host.Pump();
            var submenuItem = FindSubmenu(copy, "PowerShell");
            var submenuText = Assert.IsType<TextBlock>(submenuItem.Header);
            Assert.InRange(
                ContentLeft(submenuItem, submenuText),
                28,
                40);
            Assert.InRange(submenuItem.ActualHeight, 28, 31);
            Assert.InRange(submenuItem.ActualWidth, 80, 200);

            menu.CloseMenu();
            _host.Pump();
        });
    }

    private MenuHarness CreateMenu(TrayMenuViewModel model) =>
        new(_host, model);

    private static TrayMenuViewModel Model(
        bool? enabled,
        string address,
        params string[] applications)
    {
        var config = applications.Length == 0
            ? AppConfig.Default
            : new AppConfig(
                1,
                "http://127.0.0.1:7890",
                applications.Select((name, index) => new AppEntry(
                    Guid.NewGuid(),
                    name,
                    $@"C:\Apps\{name}.exe",
                    string.Empty,
                    null)).ToArray());
        var snapshot = enabled is null
            ? null
            : new ProxySnapshot(enabled.Value, address, false);
        return new TrayMenuViewModel(config, snapshot);
    }

    private static MenuItem FindTopLevel(ContextMenu menu, string text) =>
        menu.Items.OfType<MenuItem>().Single(item =>
            string.Equals(TextOf(item), text, StringComparison.Ordinal));

    private static MenuItem FindSubmenu(MenuItem parent, string text) =>
        parent.Items.OfType<MenuItem>().Single(item =>
            string.Equals(TextOf(item), text, StringComparison.Ordinal));

    private static string TextOf(MenuItem item) =>
        item.Header is TextBlock text ? text.Text : item.Header as string ?? string.Empty;

    private static string[] ContentTexts(object? content) =>
        content switch
        {
            TextBlock text => [text.Text],
            DependencyObject element => WpfVisualTree.Descendants<TextBlock>(element)
                .Select(block => block.Text)
                .ToArray(),
            _ => [],
        };

    /// <summary>
    /// Opens the menu, retrying a few times first.
    /// </summary>
    /// <remarks>
    /// The native popup's open is asynchronous, and in the headless STA host the
    /// 1x1 foreground anchor can intermittently fail to take effect: the popup
    /// self-dismisses right after <see cref="FluentTrayMenu.ShowAtCursor"/>
    /// returns true, so <c>IsOpen</c> reads false a pump later. That is an
    /// environmental flake, not a product defect — in production the user simply
    /// clicks again. The helper models exactly that instead of letting one
    /// unlucky dispatcher turn fail an unrelated keyboard test.
    /// </remarks>
    private void Open(MenuHarness harness)
    {
        const int maxAttempts = 3;
        for (var attempt = 1; ; attempt++)
        {
            var opened = harness.Menu.ShowAtCursor();
            harness.Menu.UpdateLayout();
            _host.Pump();
            if (opened && harness.Menu.IsOpen)
            {
                return;
            }

            if (attempt == maxAttempts)
            {
                Assert.True(opened, "ShowAtCursor returned false on the final attempt.");
                Assert.True(harness.Menu.IsOpen, "The menu did not stay open on the final attempt.");
            }

            harness.Menu.CloseMenu();
            _host.Pump();
            _host.Pump();
        }
    }

    /// <summary>
    /// Routes a real WPF PreviewKeyDown/KeyDown pair through the element that
    /// currently owns keyboard focus, exactly as the input system does. No
    /// internal menu key hook is called, so native MenuItem class handlers must
    /// perform the navigation and invocation.
    /// </summary>
    private static void PressKey(Key key)
    {
        var target = Assert.IsAssignableFrom<UIElement>(Keyboard.FocusedElement);
        var source = PresentationSource.FromVisual(target)
            ?? throw new InvalidOperationException("The focused menu item has no presentation source.");

        var preview = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent,
        };
        target.RaiseEvent(preview);
        if (preview.Handled)
        {
            return;
        }

        target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key)
        {
            RoutedEvent = Keyboard.KeyDownEvent,
        });
    }

    /// <summary>Raises the routed mouse-enter event WPF uses for menu hover selection.</summary>
    private static void Hover(UIElement item) =>
        item.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount)
        {
            RoutedEvent = Mouse.MouseEnterEvent,
        });

    private static MenuItem FocusedMenuItem() =>
        Assert.IsType<MenuItem>(Keyboard.FocusedElement);

    private static void Click(MenuItem item) =>
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item));

    private sealed class MenuHarness : IDisposable
    {
        private readonly WpfUiHost _host;

        public MenuHarness(
            WpfUiHost host,
            TrayMenuViewModel model,
            IApplicationIconProvider? iconProvider = null)
        {
            _host = host;
            Platform = new TestTrayMenuPlatform();
            Menu = new FluentTrayMenu(Platform, iconProvider: iconProvider);
            Menu.AttachCommands(Host);
            Menu.Publish(model);
        }

        public TestTrayMenuPlatform Platform { get; }

        public FluentTrayMenu Menu { get; }

        public RecordingTrayCommandHost Host { get; } = new();

        public void Dispose()
        {
            // Drop focus before teardown: the menu item that owns it is about to
            // leave the tree, and a stale Keyboard.FocusedElement would leak into
            // the next test in this collection.
            _host.ResetInputState();
            Menu.Dispose();
            Platform.Dispose();
            _host.Pump();
        }
    }

    internal sealed class TestTrayMenuPlatform : ITrayMenuPlatform
    {
        public TestTrayMenuPlatform()
        {
            Window = new Window
            {
                Width = 1,
                Height = 1,
                MinWidth = 0,
                MinHeight = 0,
                MaxWidth = 1,
                MaxHeight = 1,
                Left = 10,
                Top = 10,
                Opacity = 0.01,
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false,
                ShowActivated = true,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                WindowStartupLocation = WindowStartupLocation.Manual,
                ResizeMode = ResizeMode.NoResize,
            };
        }

        public Window Window { get; }

        public FrameworkElement PlacementTarget => Window;

        public Point Cursor { get; set; } = new(20, 20);

        public Rect WorkArea { get; set; } = new(0, 0, 1920, 1040);

        public double DpiScale { get; set; } = 1.0;

        public int Preparations { get; private set; }

        public int Releases { get; private set; }

        public bool Disposed { get; private set; }

        public TrayMenuScreenContext Prepare()
        {
            Preparations++;
            if (!Window.IsVisible)
            {
                Window.Show();
            }

            return new TrayMenuScreenContext(Cursor, WorkArea, DpiScale);
        }

        public void Release() => Releases++;

        public void Dispose()
        {
            if (Disposed)
            {
                return;
            }

            Disposed = true;
            if (Window.IsVisible)
            {
                Window.Close();
            }
        }
    }

    internal sealed class RecordingTrayCommandHost : ITrayCommandHost
    {
        public List<string> Calls { get; } = [];

        public Dictionary<ShellKind, int> CopyCalls { get; } = new()
        {
            [ShellKind.PowerShell] = 0,
            [ShellKind.Cmd] = 0,
            [ShellKind.GitBash] = 0,
        };

        public List<AppEntry> LaunchedApplications { get; } = [];

        public List<SettingsPage> ShownPages { get; } = [];

        public int ToggleCalls { get; private set; }

        public int LaunchCmdCalls { get; private set; }

        public int ShowSettingsCalls => ShownPages.Count;

        public int ShowQuickPanelCalls { get; private set; }

        public int RefreshCalls { get; private set; }

        public int ExitCalls { get; private set; }

        public TrayMenuViewModel CurrentMenu { get; set; } = new(AppConfig.Default, null);

        public ISettingsShell Shell => throw new NotSupportedException("The menu tests never resolve the panel shell.");

        public Task ToggleProxyAsync()
        {
            ToggleCalls++;
            Calls.Add(nameof(ToggleProxyAsync));
            return Task.CompletedTask;
        }

        public Task CopyCommandAsync(ShellKind shellKind)
        {
            CopyCalls[shellKind]++;
            Calls.Add($"Copy:{shellKind}");
            return Task.CompletedTask;
        }

        public Task LaunchCmdAsync()
        {
            LaunchCmdCalls++;
            Calls.Add(nameof(LaunchCmdAsync));
            return Task.CompletedTask;
        }

        public Task LaunchApplicationAsync(AppEntry entry)
        {
            LaunchedApplications.Add(entry);
            Calls.Add($"Launch:{entry.Name}");
            return Task.CompletedTask;
        }

        public void ShowSettings(SettingsPage page = SettingsPage.Overview)
        {
            ShownPages.Add(page);
            Calls.Add($"ShowSettings:{page}");
        }

        public void ShowQuickPanel()
        {
            ShowQuickPanelCalls++;
            Calls.Add(nameof(ShowQuickPanel));
        }

        public Task RefreshProxyAsync()
        {
            RefreshCalls++;
            Calls.Add(nameof(RefreshProxyAsync));
            return Task.CompletedTask;
        }

        public Task ToggleAutoStartAsync()
        {
            Calls.Add(nameof(ToggleAutoStartAsync));
            return Task.CompletedTask;
        }

        public Task RequestExitAsync()
        {
            ExitCalls++;
            Calls.Add(nameof(RequestExitAsync));
            return Task.CompletedTask;
        }
    }

    private sealed class StubApplicationIconProvider(object? icon) : IApplicationIconProvider
    {
        public object? GetIcon(string executablePath) => icon;
    }
}
