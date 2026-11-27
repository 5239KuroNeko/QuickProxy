using QuickProxy.App.Services;
using QuickProxy.Core.Contracts;
using Wpf.Ui.Controls;
using UiResources = QuickProxy.App.Properties.Resources;

namespace QuickProxy.App.Views;

/// <summary>
/// Explicit damaged-configuration recovery. There is no default or silent reset;
/// closing the window is the same as "cancel and exit".
/// </summary>
public partial class ConfigurationRecoveryWindow : FluentWindow
{
    public ConfigurationRecoveryWindow()
    {
        InitializeComponent();
    }

    public event Action<ConfigurationRecoveryChoice>? ChoiceSelected;

    public void ShowPrompt(ConfigurationException failure)
    {
        ArgumentNullException.ThrowIfNull(failure);

        HeadingText.Text = failure.Kind switch
        {
            ConfigurationErrorKind.Corrupt => UiResources.RecoveryHeadingCorrupt,
            ConfigurationErrorKind.UnsupportedVersion => UiResources.RecoveryHeadingUnsupportedVersion,
            ConfigurationErrorKind.Unreadable => UiResources.RecoveryHeadingUnreadable,
            ConfigurationErrorKind.Unwritable => UiResources.RecoveryHeadingUnwritable,
            ConfigurationErrorKind.BackupUnavailable => UiResources.RecoveryHeadingBackupUnavailable,
            _ => UiResources.RecoveryHeadingGeneric,
        };
        FailureText.Text = failure.Message;
        Show();
        Activate();
    }

    private void RestoreButton_Click(object sender, System.Windows.RoutedEventArgs e) =>
        ChoiceSelected?.Invoke(ConfigurationRecoveryChoice.RestoreBackup);

    private void ResetButton_Click(object sender, System.Windows.RoutedEventArgs e) =>
        ChoiceSelected?.Invoke(ConfigurationRecoveryChoice.Reset);

    private void ExitButton_Click(object sender, System.Windows.RoutedEventArgs e) =>
        ChoiceSelected?.Invoke(ConfigurationRecoveryChoice.Exit);
}
