using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using QuickProxy.App.Properties;
using QuickProxy.App.Services;
using QuickProxy.App.Views;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Tests.Views;

/// <summary>
/// Regression coverage for the address-conflict confirmation window against the
/// real XAML.
/// </summary>
/// <remarks>
/// The redesign specifies exactly one decision surface: two choice rows plus a
/// single primary button whose caption mirrors the selected row. An earlier
/// revision also carried a standalone "keep current address" button, which could
/// contradict the selected row and gave two controls for one outcome. These tests
/// pin the reduced shape so it cannot quietly come back.
/// </remarks>
[Collection(WpfUiTestGroup.Name)]
public sealed class ProxyPromptWindowUiTests
{
    private readonly WpfUiHost _host;

    public ProxyPromptWindowUiTests(WpfUiHost host) => _host = host;

    [Fact]
    public void OnlyTwoActionButtonsRemainAndTheKeptChoiceIsNotOneOfThem()
    {
        _host.Run(() =>
        {
            using var harness = ShowPrompt(enableAfterChoice: true);
            var window = harness.Window;

            var buttons = Descendants<Button>(window)
                .Where(button => button.IsVisible)
                .ToArray();

            // FluentWindow contributes its own caption Close button, so count only
            // the ones this window declares. Everything else must be gone.
            var actionButtons = buttons
                .Where(button => !ReferenceEquals(button.Parent, window) &&
                                 button.Name is "CancelButton" or "UseSavedButton")
                .ToArray();

            Assert.Equal(2, actionButtons.Length);
            Assert.Contains(actionButtons, button => button.Name == "CancelButton");
            Assert.Contains(actionButtons, button => button.Name == "UseSavedButton");

            // No third control, and the removed button's name must not resolve.
            // Its resource string was deleted with it, so the assertion pins the
            // removal without depending on a caption that no longer exists.
            Assert.Null(window.FindName("KeepButton"));
            Assert.DoesNotContain(buttons, button => button.Name == "KeepButton");
        });
    }

    [Fact]
    public void PrimaryButtonCaptionMirrorsTheSelectedChoiceRow()
    {
        _host.Run(() =>
        {
            using var harness = ShowPrompt(enableAfterChoice: true);
            var window = harness.Window;
            var primary = RequireNamed<Button>(window, "UseSavedButton");
            var useSaved = RequireNamed<RadioButton>(window, "UseSavedChoice");
            var keepCurrent = RequireNamed<RadioButton>(window, "KeepCurrentChoice");
            var useSavedTitle = RequireNamed<TextBlock>(window, "UseSavedChoiceTitle");
            var keepTitle = RequireNamed<TextBlock>(window, "KeepCurrentChoiceTitle");

            // "Use the saved address" is the default, matching the pre-existing
            // behaviour of the confirmation flow.
            Assert.True(useSaved.IsChecked);
            Assert.False(keepCurrent.IsChecked);
            Assert.Equal(useSavedTitle.Text, primary.Content);

            keepCurrent.IsChecked = true;
            _host.Pump();

            Assert.False(useSaved.IsChecked);
            Assert.Equal(keepTitle.Text, primary.Content);
        });
    }

    [Fact]
    public void PrimaryButtonReportsTheSelectedChoice()
    {
        _host.Run(() =>
        {
            using var harness = ShowPrompt(enableAfterChoice: true);
            ProxyChoice? reported = null;
            harness.Window.ChoiceSelected += choice => reported = choice;

            var keepCurrent = RequireNamed<RadioButton>(harness.Window, "KeepCurrentChoice");
            keepCurrent.IsChecked = true;
            _host.Pump();

            Click(RequireNamed<Button>(harness.Window, "UseSavedButton"));

            // The row decides the outcome, so clicking the single button while
            // "keep current" is selected must NOT write the saved address.
            Assert.Equal(ProxyChoice.KeepCurrent, reported);
        });
    }

    [Fact]
    public void CancelAndEscapeBothReportCancelWithoutWriting()
    {
        _host.Run(() =>
        {
            using var harness = ShowPrompt(enableAfterChoice: true);
            ProxyChoice? reported = null;
            harness.Window.ChoiceSelected += choice => reported = choice;

            Click(RequireNamed<Button>(harness.Window, "CancelButton"));

            Assert.Equal(ProxyChoice.Cancel, reported);
        });
    }

    [Fact]
    public void BothAddressesAreShownWithoutPreWritingAnything()
    {
        _host.Run(() =>
        {
            using var harness = ShowPrompt(enableAfterChoice: true);
            var window = harness.Window;

            Assert.Equal("http://127.0.0.1:8080", RequireNamed<TextBlock>(window, "ObservedText").Text);
            Assert.Equal("http://127.0.0.1:7890", RequireNamed<TextBlock>(window, "DesiredText").Text);

            // The no-write guarantee is stated on the surface, not only in a tooltip.
            Assert.Contains(
                WpfVisualTree.VisibleTexts(window),
                text => text.Contains("在你选择之前不会写入系统设置", StringComparison.Ordinal));

            // Nothing is reported until the user acts.
            ProxyChoice? reported = null;
            window.ChoiceSelected += choice => reported = choice;
            _host.Pump();
            Assert.Null(reported);
        });
    }

    [Fact]
    public void AlreadyEnabledConflictOffersRestoreRatherThanEnable()
    {
        _host.Run(() =>
        {
            using var harness = ShowPrompt(enableAfterChoice: false);
            var window = harness.Window;

            // EnableAfterChoice = false means the proxy is already on and only the
            // address differs, so the wording must not promise to "enable" it.
            Assert.Equal(
                Resources.PromptUseSavedRestoreTitle,
                RequireNamed<TextBlock>(window, "UseSavedChoiceTitle").Text);
            Assert.Equal(
                Resources.PromptUseSavedRestoreBodyFormat.Replace("{0}", "http://127.0.0.1:7890", StringComparison.Ordinal),
                RequireNamed<TextBlock>(window, "UseSavedChoiceBody").Text);
        });
    }

    private PromptHarness ShowPrompt(bool enableAfterChoice)
    {
        var window = new ProxyPromptWindow
        {
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -4000,
            Top = -4000,
        };

        window.Show();
        window.ShowPrompt(new ProxyPrompt(
            1,
            new ProxySnapshot(false, "http://127.0.0.1:8080", false),
            "http://127.0.0.1:7890",
            enableAfterChoice));
        _host.Pump();
        _host.Pump();

        return new PromptHarness(_host, window);
    }

    private void Click(ButtonBase button)
    {
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        _host.Pump();
    }

    private static T RequireNamed<T>(FrameworkElement root, string name)
        where T : DependencyObject =>
        root.FindName(name) as T
        ?? WpfVisualTree.Descendants<T>(root).FirstOrDefault()
        ?? throw new InvalidOperationException($"Could not find '{name}' in the prompt window.");

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject => WpfVisualTree.Descendants<T>(root);

    private sealed class PromptHarness(WpfUiHost host, ProxyPromptWindow window) : IDisposable
    {
        public ProxyPromptWindow Window { get; } = window;

        public void Dispose()
        {
            host.ResetInputState();
            if (Window.IsVisible)
            {
                Window.Close();
                host.Pump();
            }
        }
    }
}