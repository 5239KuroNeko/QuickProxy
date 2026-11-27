using System.Windows;
using UiResources = QuickProxy.App.Properties.Resources;
using Wpf.Ui.Controls;

namespace QuickProxy.App.Views;

/// <summary>
/// Minimal modal confirmation used by the settings shell for destructive or
/// unsaved-work decisions. It is a FluentWindow so it shares the same title bar
/// and backdrop as the rest of the shell, and it never performs an action
/// itself: it only reports which button the user chose.
/// </summary>
public partial class ConfirmWindow : FluentWindow
{
    public ConfirmWindow()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Configures the dialog. <paramref name="primaryText"/> is the affirmative
    /// action and carries the primary styling; <paramref name="secondaryText"/> is
    /// the explicit alternative. Cancelling (the third button, Esc, or the close
    /// box) is always the no-change path.
    /// </summary>
    public void Configure(
        string heading,
        string body,
        string primaryText,
        string secondaryText,
        string cancelText = "")
    {
        HeadingText.Text = heading;
        BodyText.Text = body;
        PrimaryButton.Content = primaryText;
        SecondaryButton.Content = secondaryText;

        var cancel = string.IsNullOrEmpty(cancelText) ? UiResources.PromptCancelButton : cancelText;
        CancelButton.Content = cancel;
        Title = heading;
        TitleBar.Title = heading;
    }

    /// <summary>The chosen outcome; <c>null</c> until a button closes the dialog.</summary>
    internal ConfirmOutcome? Outcome { get; private set; }

    private void PrimaryButton_Click(object sender, RoutedEventArgs e) => Close(ConfirmOutcome.Primary);

    private void SecondaryButton_Click(object sender, RoutedEventArgs e) => Close(ConfirmOutcome.Secondary);

    private void CancelButton_Click(object sender, RoutedEventArgs e) => Close(ConfirmOutcome.Cancel);

    private void Close(ConfirmOutcome outcome)
    {
        Outcome = outcome;
        DialogResult = outcome != ConfirmOutcome.Cancel;
        Close();
    }
}

/// <summary>Which button dismissed a <see cref="ConfirmWindow"/>.</summary>
internal enum ConfirmOutcome
{
    Primary,

    Secondary,

    Cancel,
}