// Renders the redesigned QuickProxy surfaces to PNG files so the layout can be
// reviewed against docs/ui-redesign/mockups without launching the tray app.
//
// This is a development aid, not part of the product or the test suite.
// Run:  dotnet run --project tools/RenderScreenshots -c Debug
// QP_LANGUAGE=zh-CN|en|ja selects the UI language; QP_DARK=1 selects dark mode.
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QuickProxy.App.Lifecycle;
using QuickProxy.App.Models;
using QuickProxy.App.Services;
using QuickProxy.App.ViewModels;
using QuickProxy.App.Views;
using QuickProxy.Core.Contracts;
using Wpf.Ui.Appearance;
using Wpf.Ui.Markup;
using Application = System.Windows.Application;

namespace RenderScreenshots;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var outputDirectory = args.Length > 0
            ? args[0]
            : Path.Combine(FindRepositoryRoot(), "artifacts", "ui-screenshots");
        Directory.CreateDirectory(outputDirectory);

        var thread = new Thread(() => Run(outputDirectory));
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Console.WriteLine($"Screenshots written to {outputDirectory}");
        return 0;
    }

    private static void Run(string outputDirectory)
    {
        var culture = UiCultureSelector.Select(
            Environment.GetEnvironmentVariable("QP_LANGUAGE"), CultureInfo.CurrentUICulture);
        QuickProxy.App.Properties.Resources.Culture = culture;
        CultureInfo.CurrentUICulture = culture;
        var dark = Environment.GetEnvironmentVariable("QP_DARK") == "1";
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        application.Resources.MergedDictionaries.Add(new ThemesDictionary
        {
            Theme = dark ? ApplicationTheme.Dark : ApplicationTheme.Light,
        });
        application.Resources.MergedDictionaries.Add(new ControlsDictionary());
        application.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri(
                dark
                    ? "pack://application:,,,/QuickProxy.App;component/Themes/Tokens.Dark.xaml"
                    : "pack://application:,,,/QuickProxy.App;component/Themes/Tokens.Light.xaml",
                UriKind.Absolute),
        });
        application.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/QuickProxy.App;component/Themes/Controls.xaml", UriKind.Absolute),
        });

        if (Environment.GetEnvironmentVariable("QP_THEME_DIAG") == "1")
        {
            ThemeDiagnostics.Run();
            application.Shutdown();
            return;
        }

        try
        {
            RenderSettings(outputDirectory);
            RenderPanel(outputDirectory);
            RenderPrompt(outputDirectory);
        }
        finally
        {
            application.Shutdown();
        }
    }

    private static AppConfig SampleConfig() => new(
        1,
        "http://127.0.0.1:7890",
        [
            new AppEntry(Guid.NewGuid(), "Discord", @"C:\Users\Example\AppData\Local\Discord\Discord.exe", string.Empty, null),
            new AppEntry(Guid.NewGuid(), "Visual Studio Code", @"C:\Users\Example\AppData\Local\Programs\VSCode\Code.exe", string.Empty, null),
        ],
        language: Environment.GetEnvironmentVariable("QP_LANGUAGE"),
        theme: WindowThemePreference.System);

    private static SettingsViewModel CreateViewModel(ISettingsShell? shell = null) =>
        new(
            SampleConfig(),
            new NoopStore(),
            static (_, _) => Task.CompletedTask,
            new NoopNotifier(),
            shell: shell);

    private static void RenderSettings(string outputDirectory)
    {
        var viewModel = CreateViewModel();
        viewModel.UpdateSystemSnapshot(new ProxySnapshot(true, "127.0.0.1:7890", false));

        var window = new SettingsWindow
        {
            DataContext = viewModel,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -6000,
            Top = -6000,
            // The window's own default. Reviewing at any other size hides the
            // cramped-layout defects the default dimensions actually produce.
            Width = double.Parse(System.Environment.GetEnvironmentVariable("QP_W") ?? "1000", System.Globalization.CultureInfo.InvariantCulture),
            Height = double.Parse(System.Environment.GetEnvironmentVariable("QP_H") ?? "850", System.Globalization.CultureInfo.InvariantCulture),
        };
        window.Show();
        Pump();
        Pump();

        foreach (var (page, name) in new[]
        {
            (SettingsPage.Overview, "settings-overview"),
            (SettingsPage.Proxy, "settings-proxy"),
            (SettingsPage.Applications, "settings-applications"),
            (SettingsPage.Startup, "settings-startup"),
            (SettingsPage.Help, "settings-help"),
        })
        {
            window.NavigateTo(page);
            Pump();
            Pump();
            Capture(window, Path.Combine(outputDirectory, $"{name}.png"));
        }

        window.AllowClose = true;
        window.Close();
        Pump();
    }

    private static void RenderPanel(string outputDirectory)
    {
        var menu = new TrayMenuViewModel(
            SampleConfig(),
            new ProxySnapshot(true, "http://127.0.0.1:7890", false));
        var viewModel = new QuickPanelViewModel(menu);
        var window = new QuickPanelWindow
        {
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -6000,
            Top = -6000,
        };
        window.Show();
        window.UpdatePanel(viewModel);
        Pump();
        Pump();
        Capture(window, Path.Combine(outputDirectory, "quick-panel.png"));
        window.Close();
        Pump();
    }

    private static void RenderPrompt(string outputDirectory)
    {
        var window = new ProxyPromptWindow
        {
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -6000,
            Top = -6000,
        };
        window.Show();
        window.ShowPrompt(new ProxyPrompt(
            1,
            new ProxySnapshot(false, "http://127.0.0.1:8080", false),
            "http://127.0.0.1:7890",
            EnableAfterChoice: true));
        Pump();
        Pump();
        Capture(window, Path.Combine(outputDirectory, "proxy-prompt.png"));

        // Selecting the second row must relabel the single primary button.
        var keep = (System.Windows.Controls.RadioButton)window.FindName("KeepCurrentChoice");
        keep.IsChecked = true;
        Pump();
        Pump();
        Capture(window, Path.Combine(outputDirectory, "proxy-prompt-keep.png"));

        window.Close();
        Pump();
    }

    private static void Capture(Window window, string path)
    {
        window.UpdateLayout();
        var width = (int)Math.Ceiling(window.ActualWidth);
        var height = (int)Math.Ceiling(window.ActualHeight);
        if (width <= 0 || height <= 0)
        {
            Console.Error.WriteLine($"Skipping {path}: window has no size.");
            return;
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);

        // The window chrome is drawn by WPF for ExtendsContentIntoTitleBar, so
        // rendering the visual tree captures the full surface deterministically.
        bitmap.Render(window);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
        Console.WriteLine($"  {Path.GetFileName(path)}  {width}x{height}");
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle,
            new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "QuickProxy.sln")))
            {
                return directory.FullName;
            }
        }

        return AppContext.BaseDirectory;
    }

    private sealed class NoopStore : QuickProxy.Core.Contracts.IConfigStore
    {
        public Task<AppConfig> LoadAsync(CancellationToken cancellationToken) =>
            Task.FromResult(AppConfig.Default);

        public Task SaveAsync(AppConfig config, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<AppConfig> RestoreBackupAsync(CancellationToken cancellationToken) =>
            Task.FromResult(AppConfig.Default);

        public Task<AppConfig> ResetAsync(CancellationToken cancellationToken) =>
            Task.FromResult(AppConfig.Default);
    }

    private sealed class NoopNotifier : IUserNotifier
    {
        public void ShowInfo(string message)
        {
        }

        public void ShowWarning(string message)
        {
        }

        public void ShowError(string message)
        {
        }
    }
}
