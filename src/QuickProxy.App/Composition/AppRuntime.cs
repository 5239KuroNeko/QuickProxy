using QuickProxy.App.Properties;
using QuickProxy.App.Controller;
using QuickProxy.App.Services;
using QuickProxy.App.Views;
using QuickProxy.Core.Contracts;
using QuickProxy.Core.Proxy;
using QuickProxy.Windows.Files;
using QuickProxy.Windows.Launching;
using QuickProxy.Windows.Proxy;

namespace QuickProxy.App.Composition;

/// <summary>
/// Primary-instance composition root. Construction order is deliberate:
/// tray/notifier exist before the monitor so an initial degraded notification is
/// visible, and the monitor failure event is subscribed before the coordinator
/// constructor calls Start(). Only one config store instance is used for load,
/// save, restore and reset.
/// </summary>
public sealed class AppRuntime : IDisposable
{
    private readonly AppController _controller;
    private readonly WpfProxyPrompter _prompter;
    private readonly MonitorRetryScheduler _monitorRetry;
    private bool _disposed;

    private AppRuntime(
        AppController controller,
        WpfProxyPrompter prompter,
        MonitorRetryScheduler monitorRetry)
    {
        _controller = controller;
        _prompter = prompter;
        _monitorRetry = monitorRetry;
    }

    public static AppRuntime Create(AppConfig config, IConfigStore store, bool firstRun = false, bool minimized = false)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(store);

        var dispatcher = new WpfDispatcher();
        var tray = new TrayIcon(dispatcher);
        ProxyControl? proxy = null;
        WpfProxyPrompter? prompter = null;
        MonitorRetryScheduler? retryScheduler = null;

        try
        {
            var notifier = new TrayUserNotifier(tray);
            var reporter = new NonFatalErrorReporter(notifier, dispatcher);

            var monitor = new WindowsProxyMonitor();
            var monitorRetry = new MonitorRetryScheduler(monitor.Start);
            retryScheduler = monitorRetry;
            monitor.MonitoringFailed += exception =>
            {
                reporter.ReportOnce(
                    "monitor",
                    Resources.WarningMonitorDegraded.Replace("{0}", exception.Message, StringComparison.Ordinal));
                // Retry the idempotent native channel; repeated failures schedule
                // another attempt, a success stops without duplicate subscriptions.
                monitorRetry.RequestRetry();
            };

            prompter = new WpfProxyPrompter(dispatcher);
            var coordinator = new ProxyCoordinator(
                new WindowsSystemProxy(),
                monitor,
                prompter);
            proxy = new ProxyControl(coordinator);

            var settingsWindows = new SettingsWindowService(
                dispatcher,
                static () => new SettingsWindowAdapter(new SettingsWindow()));

            var autoStart = new AutoStartManager();

            var controller = new AppController(
                config,
                store,
                proxy,
                new WindowsProcessLauncher(),
                new ClipboardService(),
                tray,
                notifier,
                reporter,
                dispatcher,
                settingsWindows,
                new WpfAppShutdown(dispatcher),
                new WpfFilePickerService(),
                autoStart,
                new PhysicalFileSystem(),
                showFirstUseNotice: firstRun && !minimized);

            return new AppRuntime(controller, prompter, monitorRetry);
        }
        catch
        {
            retryScheduler?.Dispose();
            proxy?.Dispose();
            prompter?.Dispose();
            tray.Dispose();
            throw;
        }
    }

    public void Start() => _controller.Start();

    public void ShowSettings() => _controller.ShowSettings();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _monitorRetry.Dispose();
        try
        {
            _controller.Dispose();
        }
        finally
        {
            _prompter.Dispose();
        }
    }
}
