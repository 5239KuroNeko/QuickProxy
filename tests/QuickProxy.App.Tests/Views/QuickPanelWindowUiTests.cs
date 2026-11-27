using System.Windows;
using System.Windows.Controls;
using QuickProxy.App.Models;
using QuickProxy.App.Properties;
using QuickProxy.App.ViewModels;
using QuickProxy.App.Views;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Tests.Views;

/// <summary>
/// The tray quick panel is a glance surface: status, quick launches and copy
/// commands. The footer action strip it used to carry duplicated the tray menu
/// and made the panel look like a settings dialog, so it was removed.
/// </summary>
[Collection(WpfUiTestGroup.Name)]
public sealed class QuickPanelWindowUiTests
{
    private readonly WpfUiHost _host;

    public QuickPanelWindowUiTests(WpfUiHost host) => _host = host;

    [Fact]
    public void PanelEndsAfterItsContentInsteadOfASeparateActionFooter()
    {
        _host.Run(() =>
        {
            var menu = new TrayMenuViewModel(
                new AppConfig(1, "http://10.0.0.1:8080", [], language: "zh-CN"),
                new ProxySnapshot(true, "10.0.0.1:8080", false));
            var viewModel = new QuickPanelViewModel(menu);
            var window = new QuickPanelWindow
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

                // The footer action strip is gone: its captions may not still be
                // reachable in the live visual tree. The archived zh-CN values are
                // spelled out because the keys were removed from the resx.
                var visibleTexts = WpfVisualTree
                    .Descendants<TextBlock>(window)
                    .Where(block => block.IsVisible)
                    .Select(block => block.Text)
                    .ToArray();
                Assert.DoesNotContain("设置", visibleTexts);
                Assert.DoesNotContain("刷新状态", visibleTexts);
                Assert.DoesNotContain("退出", visibleTexts);

                // The "view all" link next to the copy-command heading duplicated
                // the tray menu's copy entries, so it was removed as well.
                Assert.DoesNotContain("查看全部", visibleTexts);
                Assert.Empty(WpfVisualTree.FindButtonsByContent(window, "查看全部"));

                // "Manage" is a different action on the applications section and
                // keeps the handler that the removed link also pointed at.
                Assert.Single(WpfVisualTree.FindButtonsByContent(window, Resources.PanelManageButton));

                // The panel still shows its real content, so removing the footer
                // did not take the useful surface with it.
                Assert.Contains(Resources.PanelCurrentStatus, visibleTexts);
                Assert.True(window.ActualHeight > 0, "The panel did not lay out after the footer removal.");
            }
            finally
            {
                _host.ResetInputState();
                window.AllowClose = true;
                window.Close();
                _host.Pump();
            }
        });
    }

    [Fact]
    public void PanelRendersInTheSelectedLanguageRatherThanTheSystemCulture()
    {
        _host.Run(() =>
        {
            var previousCulture = System.Globalization.CultureInfo.CurrentUICulture;
            var previousResources = Resources.Culture;
            try
            {
                // A saved English choice must survive an ambient Chinese culture:
                // this is the "English is selected but the UI stays Chinese" bug.
                Resources.Culture = System.Globalization.CultureInfo.GetCultureInfo("en");
                System.Globalization.CultureInfo.CurrentUICulture =
                    System.Globalization.CultureInfo.GetCultureInfo("zh-CN");

                var menu = new TrayMenuViewModel(
                    new AppConfig(1, "http://10.0.0.1:8080", [], language: "en"),
                    new ProxySnapshot(true, "10.0.0.1:8080", false));
                var window = new QuickPanelWindow
                {
                    DataContext = new QuickPanelViewModel(menu),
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

                    var visibleTexts = WpfVisualTree
                        .Descendants<TextBlock>(window)
                        .Where(block => block.IsVisible)
                        .Select(block => block.Text)
                        .ToArray();
                    Assert.Contains("Current state", visibleTexts);
                    Assert.DoesNotContain("当前状态", visibleTexts);
                }
                finally
                {
                    _host.ResetInputState();
                    window.AllowClose = true;
                    window.Close();
                    _host.Pump();
                }
            }
            finally
            {
                Resources.Culture = previousResources;
                System.Globalization.CultureInfo.CurrentUICulture = previousCulture;
            }
        });
    }
}
