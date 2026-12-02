using QuickProxy.App.Configuration;
using QuickProxy.Core.Configuration;
using QuickProxy.Core.Contracts;
using QuickProxy.Core.Launching;
using QuickProxy.Windows.Launching;
using UiResources = QuickProxy.App.Properties.Resources;
using WpfMessageBox = System.Windows.MessageBox;

namespace QuickProxy.App.Lifecycle;

/// <summary>
/// Shortcut entry point: load config, launch one configured app with proxy env,
/// then exit. Skips the tray single-instance gate on purpose.
/// </summary>
internal static class HeadlessApplicationLauncher
{
    public static int Run(Guid applicationId)
    {
        try
        {
            var store = new JsonConfigStore(ConfigDirectoryResolver.Resolve());
            var config = store.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
            var entry = config.Applications.FirstOrDefault(app => app.Id == applicationId);
            if (entry is null)
            {
                ShowError(UiResources.LaunchAppNotFound.Replace("{0}", applicationId.ToString("D"), StringComparison.Ordinal));
                return 1;
            }

            var endpoint = ProxyEndpoint.Parse(config.ProxyAddress);
            var launcher = new WindowsProcessLauncher();
            launcher.Start(LaunchSpecFactory.ForApplication(entry, endpoint, config.NoProxy));
            return 0;
        }
        catch (Exception exception)
        {
            ShowError(
                UiResources.ErrorLaunchApplicationFailed
                    .Replace("{0}", applicationId.ToString("D"), StringComparison.Ordinal)
                    .Replace("{1}", exception.Message, StringComparison.Ordinal));
            return 1;
        }
    }

    private static void ShowError(string message) =>
        WpfMessageBox.Show(
            message,
            UiResources.AppTitle,
            System.Windows.MessageBoxButton.OK,
            System.Windows.MessageBoxImage.Error);
}
