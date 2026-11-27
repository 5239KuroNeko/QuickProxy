using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Wpf.Ui.Appearance;
using Wpf.Ui.Markup;

namespace QuickProxy.App.Tests.Views;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class WpfUiTestGroup : ICollectionFixture<WpfUiHost>
{
    public const string Name = "QuickProxy WPF UI";
}

/// <summary>
/// One real WPF Application/Dispatcher for the UI regression tests. The app's
/// XAML resources are initialized, but <c>App.OnStartup</c> is deliberately not
/// run: no single-instance gate, runtime, tray, or live proxy is created.
/// </summary>
public sealed class WpfUiHost : IDisposable
{
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private readonly Dispatcher _dispatcher;
    private readonly Application _application;
    private Exception? _startupFailure;
    private bool _disposed;

    public WpfUiHost()
    {
        _thread = new Thread(RunApplicationThread)
        {
            IsBackground = true,
            Name = "QuickProxy WPF UI test dispatcher",
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();

        if (!_ready.Wait(TimeSpan.FromSeconds(30)))
        {
            throw new TimeoutException("The WPF test dispatcher did not start in time.");
        }

        if (_startupFailure is not null)
        {
            throw new InvalidOperationException("The WPF test host failed to initialize.", _startupFailure);
        }

        _dispatcher = Dispatcher.FromThread(_thread)
            ?? throw new InvalidOperationException("The WPF test dispatcher is unavailable.");
        _application = Application.Current
            ?? throw new InvalidOperationException("The test Application was not created.");
    }

    /// <summary>Runs an action on the STA dispatcher thread and rethrows its failure.</summary>
    public void Run(Action action)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(action);

        if (Environment.CurrentManagedThreadId == _thread.ManagedThreadId)
        {
            action();
            return;
        }

        _dispatcher.Invoke(action);
    }

    /// <summary>
    /// Clears the process-wide keyboard focus and flushes pending input work.
    /// Keyboard.FocusedElement is static, so one test's focused menu item can
    /// otherwise outlive its window and make the next test depend on ordering.
    /// </summary>
    public void ResetInputState()
    {
        if (Environment.CurrentManagedThreadId != _thread.ManagedThreadId)
        {
            _dispatcher.Invoke(ResetInputState);
            return;
        }

        Keyboard.ClearFocus();
        Mouse.Capture(null);
        Pump(DispatcherPriority.Input);
    }

    /// <summary>Lets bindings, layout and Loaded/Render work settle on the WPF thread.</summary>
    public void Pump(DispatcherPriority priority = DispatcherPriority.ApplicationIdle)
    {
        if (Environment.CurrentManagedThreadId != _thread.ManagedThreadId)
        {
            _dispatcher.Invoke(() => Pump(priority));
            return;
        }

        var frame = new DispatcherFrame();
        _dispatcher.BeginInvoke(priority, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        try
        {
            _dispatcher.Invoke(() => _application.Shutdown());
        }
        catch (InvalidOperationException)
        {
            // The dispatcher may already have shut down because a test closed it.
        }

        _thread.Join(TimeSpan.FromSeconds(10));
        _ready.Dispose();
    }

    private void RunApplicationThread()
    {
        try
        {
            // Do not construct QuickProxy.App.App here. WPF schedules the
            // Application.Startup callback from its constructor, so an App
            // instance would run the real OnStartup/AppRuntime in tests. A plain
            // Application with the same app resources keeps the UI tests in a
            // resource-only host: no tray, runtime, registry, or live proxy.
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            application.Resources.MergedDictionaries.Add(
                new ThemesDictionary { Theme = ApplicationTheme.Dark });
            application.Resources.MergedDictionaries.Add(new ControlsDictionary());

            // The redesigned shell resolves its own Qp.* styles and QuickProxy.*
            // tokens; merge them exactly as App.xaml does so the tests exercise
            // the real visual tree rather than a partially styled one.
            application.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri(
                    "pack://application:,,,/QuickProxy.App;component/Themes/Tokens.Dark.xaml",
                    UriKind.Absolute),
            });
            application.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri(
                    "pack://application:,,,/QuickProxy.App;component/Themes/Controls.xaml",
                    UriKind.Absolute),
            });

            _ready.Set();
            Dispatcher.Run();
        }
        catch (Exception exception)
        {
            _startupFailure = exception;
            _ready.Set();
        }
    }
}

internal static class WpfVisualTree
{
    public static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        var count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (var index = 0; index < count; index++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, index);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var descendant in Descendants<T>(child))
            {
                yield return descendant;
            }
        }
    }

    public static T RequireNamed<T>(FrameworkElement root, string name)
        where T : DependencyObject =>
        root.FindName(name) as T
        ?? Descendants<T>(root).FirstOrDefault()
        ?? throw new InvalidOperationException($"Could not find '{name}' in the window.");

    public static System.Windows.Controls.Button FindButtonByContent(DependencyObject root, string content) =>
        Descendants<System.Windows.Controls.Button>(root)
            .Single(button => string.Equals(button.Content as string, content, StringComparison.Ordinal));

    public static System.Windows.Controls.Button[] FindButtonsByContent(DependencyObject root, string content) =>
        Descendants<System.Windows.Controls.Button>(root)
            .Where(button => string.Equals(button.Content as string, content, StringComparison.Ordinal))
            .ToArray();

    public static string[] VisibleTexts(DependencyObject root) =>
        Descendants<System.Windows.Controls.TextBlock>(root)
            .Where(block => block.IsVisible && !string.IsNullOrWhiteSpace(block.Text))
            .Select(block => block.Text)
            .ToArray();

    public static System.Windows.Controls.TextBox FindTextBoxByBindingPath(DependencyObject root, string path) =>
        Descendants<System.Windows.Controls.TextBox>(root)
            .Single(box =>
                System.Windows.Data.BindingOperations.GetBindingExpression(
                    box,
                    System.Windows.Controls.TextBox.TextProperty)?.ParentBinding.Path.Path == path);
}
