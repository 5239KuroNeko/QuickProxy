using QuickProxy.App.Properties;
using QuickProxy.App.Services;
using QuickProxy.Core.Contracts;
using System.Windows;
using System.Windows.Input;
using Wpf.Ui.Controls;
using UiResources = QuickProxy.App.Properties.Resources;

namespace QuickProxy.App.Views;

/// <summary>
/// Non-modal prompt used by the coordinator. The window never writes anything
/// itself; it only reports a user choice, or lets Closed resolve as Cancel.
/// </summary>
/// <remarks>
/// The redesign's contract for this window: the heading names the actual
/// conflict, both addresses are shown side by side, and the primary button text
/// always mirrors the selected row. Nothing is pre-written and the selection is
/// never changed on the user's behalf, so a cancel can only ever mean "no change".
/// </remarks>
public partial class ProxyPromptWindow : FluentWindow, IProxyPromptView
{
    private ProxyPrompt? _prompt;

    public ProxyPromptWindow()
    {
        InitializeComponent();
        PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape)
            {
                args.Handled = true;
                Close();
            }
        };
    }

    public event Action<ProxyChoice>? ChoiceSelected;

    event EventHandler? IProxyPromptView.Closed
    {
        add => Closed += value;
        remove => Closed -= value;
    }

    public void ShowPrompt(ProxyPrompt prompt)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        _prompt = prompt;

        var observed = string.IsNullOrEmpty(prompt.Observed.Server)
            ? UiResources.PromptEmptyAddress
            : prompt.Observed.Server;

        // The heading must name this scenario, not a generic conflict: enabling a
        // proxy and repairing an already-enabled one are different situations and
        // the spec asks for distinct wording for each.
        HeadingText.Text = prompt.EnableAfterChoice
            ? UiResources.PromptHeadingEnable
            : UiResources.PromptHeadingEnabled;
        ExplanationText.Text = prompt.EnableAfterChoice
            ? UiResources.PromptExplanationEnable
            : UiResources.PromptExplanationEnabled;

        if (prompt.EnableAfterChoice)
        {
            UseSavedChoiceTitle.Text = UiResources.PromptUseSavedChoiceTitle;
            UseSavedChoiceBody.Text = UiResources.PromptUseSavedChoiceBodyFormat
                .Replace("{0}", prompt.DesiredServer, StringComparison.Ordinal);
            KeepCurrentChoiceTitle.Text = UiResources.PromptKeepCurrentChoiceTitle;
            KeepCurrentChoiceBody.Text = UiResources.PromptKeepCurrentChoiceBody;
        }
        else
        {
            // Already enabled, only the address differs: "restore" instead of
            // "enable", and keeping the current address writes nothing at all.
            UseSavedChoiceTitle.Text = UiResources.PromptUseSavedRestoreTitle;
            UseSavedChoiceBody.Text = UiResources.PromptUseSavedRestoreBodyFormat
                .Replace("{0}", prompt.DesiredServer, StringComparison.Ordinal);
            KeepCurrentChoiceTitle.Text = UiResources.PromptKeepCurrentChoiceTitle;
            KeepCurrentChoiceBody.Text = UiResources.PromptKeepCurrentRetainBody;
        }

        ObservedText.Text = observed;
        DesiredText.Text = prompt.DesiredServer;

        // Default selection is "use the saved address", matching the previous
        // behaviour, and it is what the primary button already advertises.
        UseSavedChoice.IsChecked = true;
        SyncPrimaryButtonText();

        Show();
        Activate();
    }

    public void ClosePrompt() => Close();

    private void Choice_Checked(object sender, RoutedEventArgs e) => SyncPrimaryButtonText();

    /// <summary>
    /// Keeps the primary button caption identical to the selected row so the
    /// button can never promise something other than what is chosen.
    /// </summary>
    private void SyncPrimaryButtonText()
    {
        if (UseSavedButton is null)
        {
            // Fires during XAML load before the button exists.
            return;
        }

        UseSavedButton.Content = UseSavedChoice.IsChecked == true
            ? UseSavedChoiceTitle.Text
            : KeepCurrentChoiceTitle.Text;
    }

    /// <summary>
    /// The single action button. Its caption already mirrors the selected row, so
    /// invoking it can only ever apply the choice the user can see selected.
    /// </summary>
    private void UseSavedButton_Click(object sender, RoutedEventArgs e) =>
        ChoiceSelected?.Invoke(UseSavedChoice.IsChecked == true ? ProxyChoice.UseSaved : ProxyChoice.KeepCurrent);

    private void CancelButton_Click(object sender, RoutedEventArgs e) =>
        ChoiceSelected?.Invoke(ProxyChoice.Cancel);
}