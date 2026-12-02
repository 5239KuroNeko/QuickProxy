using System.ComponentModel;
using System.Windows;
using Wpf.Ui.Controls;

namespace QuickProxy.App.Views;

/// <summary>
/// Minimal modal confirmation used by the settings shell for unsaved-work
/// decisions. Fluent so it matches the shell chrome. It only reports which of
/// the two explicit actions the user chose — there is no cancel/close path.
/// </summary>
public partial class ConfirmWindow : FluentWindow
{
    public ConfirmWindow()
    {
        InitializeComponent();
        Closing += OnClosing;
    }

    /// <summary>
    /// Configures the dialog. <paramref name="primaryText"/> is the affirmative
    /// action (primary styling); <paramref name="secondaryText"/> is the explicit
    /// alternative (for example discard). Esc / Alt+F4 cannot dismiss it.
    /// </summary>
    public void Configure(
        string heading,
        string body,
        string primaryText,
        string secondaryText)
    {
        BodyText.Text = body;
        PrimaryButton.Content = primaryText;
        SecondaryButton.Content = secondaryText;
        Title = heading;
        TitleBar.Title = heading;
    }

    /// <summary>The chosen outcome; <c>null</c> until a button closes the dialog.</summary>
    internal ConfirmOutcome? Outcome { get; private set; }

    private void PrimaryButton_Click(object sender, RoutedEventArgs e) => Close(ConfirmOutcome.Primary);

    private void SecondaryButton_Click(object sender, RoutedEventArgs e) => Close(ConfirmOutcome.Secondary);

    private void Close(ConfirmOutcome outcome)
    {
        Outcome = outcome;
        DialogResult = true;
        Close();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        // Block system close (Esc / Alt+F4) until Save or Discard is chosen.
        if (Outcome is null)
        {
            e.Cancel = true;
        }
    }
}

/// <summary>Which button dismissed a <see cref="ConfirmWindow"/>.</summary>
internal enum ConfirmOutcome
{
    Primary,

    Secondary,
}
