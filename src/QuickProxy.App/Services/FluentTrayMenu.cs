using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using QuickProxy.App.Models;
using QuickProxy.Core.Contracts;
using Wpf.Ui.Controls;
using UiResources = QuickProxy.App.Properties.Resources;
using ContextMenu = System.Windows.Controls.ContextMenu;
using Ellipse = System.Windows.Shapes.Ellipse;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using KeyEventHandler = System.Windows.Input.KeyEventHandler;
using MenuItem = System.Windows.Controls.MenuItem;
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using TextBlock = System.Windows.Controls.TextBlock;

namespace QuickProxy.App.Services;

/// <summary>
/// The real WPF tray context menu. It owns its hidden foreground anchor, builds
/// only WPF <see cref="ContextMenu"/>/<see cref="MenuItem"/> elements, and routes
/// user actions to <see cref="ITrayCommandHost"/>. Opening the menu is purely a
/// presentation operation and never touches the system proxy.
/// </summary>
internal sealed class FluentTrayMenu : ContextMenu, IDisposable
{
    private static readonly Uri ResourceUri = new(
        "pack://application:,,,/QuickProxy.App;component/Themes/FluentTrayMenu.xaml",
        UriKind.Absolute);

    private readonly ITrayMenuPlatform _platform;
    private readonly IApplicationIconProvider _iconProvider;
    private readonly Func<bool> _isHighContrast;
    private readonly TrayMenuRefreshBuffer _refresh;
    private readonly List<MenuItem> _topLevelCommands = [];
    private ITrayCommandHost? _host;
    private TrayMenuViewModel? _currentMenu;
    private TrayMenuScreenContext _screen;
    private bool _closeHandled;
    private bool _disposed;

    public FluentTrayMenu(
        ITrayMenuPlatform platform,
        Func<bool>? isHighContrast = null,
        IApplicationIconProvider? iconProvider = null)
    {
        ArgumentNullException.ThrowIfNull(platform);

        _platform = platform;
        _iconProvider = iconProvider ?? new ExecutableIconProvider();
        _isHighContrast = isHighContrast ?? (() => SystemParameters.HighContrast);
        _refresh = new TrayMenuRefreshBuffer(ApplyMenu, () => IsOpen);

        var resources = new ResourceDictionary { Source = ResourceUri };
        Resources.MergedDictionaries.Add(resources);
        Style = (Style)resources["FluentTrayMenuContextMenuStyle"];

        StaysOpen = false;
        Placement = PlacementMode.Custom;
        CustomPopupPlacementCallback = PlacePopup;
        Closed += OnClosed;

        // WPF's MenuItem handles navigation, submenu expansion and invocation
        // natively against the actual focused/highlighted item. Only the final
        // root Escape needs a fallback: the native popup can leave our anchor
        // and buffered model alive when it closes without raising Closed in a
        // host without a nested message pump. Escape inside a submenu is left to
        // WPF so it collapses exactly one level at a time.
        AddHandler(
            Keyboard.PreviewKeyDownEvent,
            new KeyEventHandler(OnPreviewKeyDown),
            handledEventsToo: true);
    }

    public event EventHandler? Dismissed;

    public bool IsDisposed => _disposed;

    public void AttachCommands(ITrayCommandHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        ThrowIfDisposed();
        VerifyAccess();

        _host = host;
        if (_currentMenu is not null && !IsOpen)
        {
            ApplyMenu(_currentMenu);
        }
    }

    public void Publish(TrayMenuViewModel menu)
    {
        ArgumentNullException.ThrowIfNull(menu);
        ThrowIfDisposed();
        VerifyAccess();

        _refresh.Publish(menu);
    }

    public bool ShowAtCursor()
    {
        if (_disposed || IsOpen || _currentMenu is null || _host is null)
        {
            return false;
        }

        VerifyAccess();

        // A close schedules the pending-model rebuild on a later dispatcher turn
        // so the currently dispatching item is never mutated in its click frame.
        // If the user reopens before that turn, install the newest model now.
        _refresh.MenuClosed();
        ApplyPalette(TrayMenuPalette.Create(_isHighContrast()));

        TrayMenuScreenContext screen;
        try
        {
            screen = _platform.Prepare();
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"QuickProxy could not prepare the tray menu anchor: {exception}");
            _platform.Release();
            return false;
        }

        _screen = screen;
        _closeHandled = false;
        PlacementTarget = _platform.PlacementTarget;
        HorizontalOffset = 0;
        VerticalOffset = 0;
        MaxHeight = Math.Max(120, (screen.WorkArea.Height / EffectiveScale(screen)) - 24);

        try
        {
            IsOpen = true;
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"QuickProxy could not open the tray menu: {exception}");
            IsOpen = false;
            _platform.Release();
            return false;
        }

        if (!IsOpen)
        {
            _platform.Release();
            return false;
        }

        QueueInitialFocus();
        return true;
    }

    public void CloseMenu()
    {
        if (_disposed || !IsOpen)
        {
            return;
        }

        // The native popup raises Closed asynchronously (and not at all in some
        // headless STA hosts). Complete the close once here so command clicks and
        // Esc release the foreground anchor and publish the dismissal immediately;
        // a later native Closed callback is idempotent.
        IsOpen = false;
        CompleteClose();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _closeHandled = true;
        Closed -= OnClosed;
        RemoveHandler(
            Keyboard.PreviewKeyDownEvent,
            new KeyEventHandler(OnPreviewKeyDown));
        CustomPopupPlacementCallback = null;

        // Stop the popup from restoring its mouse capture as it goes away.
        // Closing the anchor immediately below makes WPF's input stack try to
        // re-establish capture on a popup that is already being torn down; that
        // path can throw in the stylus capture layer on hosts without a real
        // stylus. Releasing capture while both windows are still alive avoids it.
        StaysOpen = true;
        IsOpen = false;
        _platform.Release();
        _platform.Dispose();
        Items.Clear();
        _topLevelCommands.Clear();
        _currentMenu = null;
        _host = null;
    }

    private void ApplyMenu(TrayMenuViewModel menu)
    {
        if (_disposed)
        {
            return;
        }

        VerifyAccess();

        _currentMenu = menu;
        ApplyPalette(TrayMenuPalette.Create(_isHighContrast()));
        Items.Clear();
        _topLevelCommands.Clear();

        var copyGroupAdded = false;
        foreach (var entry in menu.Entries)
        {
            switch (entry.Kind)
            {
                case TrayMenuEntryKind.StatusHeader:
                    AddTopLevel(CreateStatusHeader(menu));
                    break;

                case TrayMenuEntryKind.Toggle:
                    AddTopLevel(CreateCommandItem(
                        entry.Kind,
                        menu.ToggleText,
                        SymbolRegular.Power20,
                        host => host.ToggleProxyAsync(),
                        isChecked: menu.State == ProxyMenuState.Enabled));
                    break;

                case TrayMenuEntryKind.CopyPowerShell when !copyGroupAdded:
                    copyGroupAdded = true;
                    AddTopLevel(CreateCopySubmenu());
                    break;

                case TrayMenuEntryKind.CopyCmd:
                case TrayMenuEntryKind.CopyGitBash:
                    break;

                case TrayMenuEntryKind.LaunchCmd:
                    AddTopLevel(CreateCommandItem(
                        entry.Kind,
                        UiResources.MenuLaunchCmd,
                        SymbolRegular.WindowConsole20,
                        host => host.LaunchCmdAsync()));
                    break;

                case TrayMenuEntryKind.Application when entry.Application is { } application:
                    AddTopLevel(CreateCommandItem(
                        entry.Kind,
                        application.Name,
                        CreateApplicationIcon(application.ExecutablePath),
                        host => host.LaunchApplicationAsync(application)));
                    break;

                case TrayMenuEntryKind.Separator:
                    Items.Add(new Separator { Tag = TrayMenuEntryKind.Separator });
                    break;

                case TrayMenuEntryKind.ManageApplications:
                    // Targets the applications page specifically, so the label now
                    // matches what actually opens.
                    AddTopLevel(CreateCommandItem(
                        entry.Kind,
                        UiResources.MenuManageApplications,
                        SymbolRegular.AppsList20,
                        null,
                        host => host.ShowSettings(SettingsPage.Applications)));
                    break;

                case TrayMenuEntryKind.QuickPanel:
                    AddTopLevel(CreateCommandItem(
                        entry.Kind,
                        UiResources.MenuQuickPanel,
                        SymbolRegular.Apps20,
                        null,
                        host => host.ShowQuickPanel()));
                    break;

                case TrayMenuEntryKind.Settings:
                    AddTopLevel(CreateCommandItem(
                        entry.Kind,
                        UiResources.MenuSettings,
                        SymbolRegular.Settings20,
                        null,
                        host => host.ShowSettings(SettingsPage.Overview)));
                    break;

                case TrayMenuEntryKind.AutoStart:
                    AddTopLevel(CreateCommandItem(
                        entry.Kind,
                        UiResources.MenuAutoStart,
                        SymbolRegular.Power20,
                        null,
                        host => host.ToggleAutoStartAsync(),
                        isChecked: menu.AutoStartEnabled));
                    break;

                case TrayMenuEntryKind.Exit:
                    AddTopLevel(CreateCommandItem(
                        entry.Kind,
                        UiResources.MenuExit,
                        SymbolRegular.SignOut20,
                        host => host.RequestExitAsync()));
                    break;
            }
        }
    }

    private void ApplyPalette(TrayMenuPalette palette)
    {
        Resources["TrayMenuSurfaceBrush"] = palette.Surface;
        Resources["TrayMenuBorderBrush"] = palette.Border;
        Resources["TrayMenuTextBrush"] = palette.Text;
        Resources["TrayMenuSecondaryTextBrush"] = palette.SecondaryText;
        Resources["TrayMenuDisabledTextBrush"] = palette.DisabledText;
        Resources["TrayMenuHoverBrush"] = palette.Hover;
        Resources["TrayMenuHoverTextBrush"] = palette.HoverText;
        Resources["TrayMenuSeparatorBrush"] = palette.Separator;
        Resources["TrayMenuCheckBrush"] = palette.Check;

        // The header is created once and can outlive a palette refresh when the
        // same menu is reopened after a theme or high-contrast change. Referencing
        // these keys dynamically keeps its text and status dot in sync instead of
        // pinning the brushes that happened to be current at creation time.
        Resources["TrayMenuStatusEnabledBrush"] = palette.Success;
        Resources["TrayMenuStatusDisabledBrush"] = palette.SecondaryText;
        Resources["TrayMenuStatusUnknownBrush"] = palette.Caution;

        Background = palette.Surface;
        BorderBrush = palette.Border;
        Foreground = palette.Text;
    }

    private static MenuItem CreateStatusHeader(TrayMenuViewModel menu)
    {
        var state = new TextBlock
        {
            Text = menu.StateText,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            MaxWidth = 208,
        };
        state.SetResourceReference(TextBlock.ForegroundProperty, "TrayMenuTextBrush");

        var address = new TextBlock
        {
            Text = menu.AddressText,
            Margin = new Thickness(0, 3, 0, 0),
            FontSize = 12,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            MaxWidth = 208,
        };
        address.SetResourceReference(TextBlock.ForegroundProperty, "TrayMenuSecondaryTextBrush");

        var text = new StackPanel
        {
            MinWidth = 162,
            MaxWidth = 208,
        };
        text.Children.Add(state);
        text.Children.Add(address);

        var dot = new Ellipse
        {
            Width = 9,
            Height = 9,
        };
        dot.SetResourceReference(
            Shape.FillProperty,
            menu.State switch
            {
                ProxyMenuState.Enabled => "TrayMenuStatusEnabledBrush",
                ProxyMenuState.Disabled => "TrayMenuStatusDisabledBrush",
                _ => "TrayMenuStatusUnknownBrush",
            });

        var item = new MenuItem
        {
            Header = text,
            Icon = dot,
            IsEnabled = false,
            Focusable = false,
            Tag = TrayMenuEntryKind.StatusHeader,
            ToolTip = menu.StatusHeaderText,
            Padding = new Thickness(8, 6, 8, 7),
        };
        ToolTipService.SetShowOnDisabled(item, true);
        AutomationProperties.SetName(item, menu.StatusHeaderText);
        return item;
    }

    private MenuItem CreateCopySubmenu()
    {
        var copy = new MenuItem
        {
            Header = CreateItemText(UiResources.MenuCopyProxyCommand),
            Icon = CreateIcon(SymbolRegular.Copy20),
            Tag = TrayMenuEntryKind.CopyPowerShell,
        };
        copy.Items.Add(CreateCommandItem(
            TrayMenuEntryKind.CopyPowerShell,
            "PowerShell",
            SymbolRegular.Code20,
            host => host.CopyCommandAsync(ShellKind.PowerShell)));
        copy.Items.Add(CreateCommandItem(
            TrayMenuEntryKind.CopyCmd,
            "CMD",
            SymbolRegular.WindowConsole20,
            host => host.CopyCommandAsync(ShellKind.Cmd)));
        copy.Items.Add(CreateCommandItem(
            TrayMenuEntryKind.CopyGitBash,
            "Git Bash",
            SymbolRegular.WindowConsole20,
            host => host.CopyCommandAsync(ShellKind.GitBash)));
        return copy;
    }

    private MenuItem CreateCommandItem(
        TrayMenuEntryKind kind,
        string text,
        SymbolRegular symbol,
        Func<ITrayCommandHost, Task>? asyncAction,
        Action<ITrayCommandHost>? syncAction = null,
        bool isChecked = false) =>
        CreateCommandItem(kind, text, CreateIcon(symbol), asyncAction, syncAction, isChecked);

    private MenuItem CreateCommandItem(
        TrayMenuEntryKind kind,
        string text,
        object icon,
        Func<ITrayCommandHost, Task>? asyncAction,
        Action<ITrayCommandHost>? syncAction = null,
        bool isChecked = false)
    {
        var item = new MenuItem
        {
            Header = CreateItemText(text),
            Icon = icon,
            Tag = kind,
            IsCheckable = kind == TrayMenuEntryKind.Toggle,
            IsChecked = isChecked,
        };

        if (_host is null)
        {
            item.IsEnabled = false;
            return item;
        }

        item.Click += (_, _) =>
        {
            if (_disposed || _host is null)
            {
                return;
            }

            CloseMenu();
            if (asyncAction is not null)
            {
                _ = ExecuteAsync(_host, kind, asyncAction);
            }
            else
            {
                ExecuteSync(_host, syncAction);
            }
        };
        return item;
    }

    private static TextBlock CreateItemText(string text) =>
        new()
        {
            Text = text,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
        };

    private static SymbolIcon CreateIcon(SymbolRegular symbol) =>
        new()
        {
            Symbol = symbol,
            FontSize = 16,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
        };

    /// <summary>
    /// Prefer the executable's own icon so favorites match Explorer; fall back
    /// to the generic app glyph when extraction fails.
    /// </summary>
    private object CreateApplicationIcon(string executablePath)
    {
        if (_iconProvider.GetIcon(executablePath) is ImageSource source)
        {
            var image = new System.Windows.Controls.Image
            {
                Source = source,
                Width = 16,
                Height = 16,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center,
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            return image;
        }

        return CreateIcon(SymbolRegular.AppGeneric20);
    }

    private void AddTopLevel(MenuItem item)
    {
        Items.Add(item);
        if (item.IsEnabled)
        {
            _topLevelCommands.Add(item);
        }
    }

    private CustomPopupPlacement[] PlacePopup(Size popupSize, Size targetSize, Point offset)
    {
        _ = targetSize;
        _ = offset;

        var point = TrayMenuPositioner.Calculate(
            _screen.Cursor,
            _screen.WorkArea,
            EffectiveScale(_screen),
            popupSize);
        return [new CustomPopupPlacement(point, PopupPrimaryAxis.Vertical)];
    }

    private void QueueInitialFocus()
    {
        Dispatcher.BeginInvoke(
            DispatcherPriority.Input,
            new Action(() =>
            {
                if (_disposed || !IsOpen)
                {
                    return;
                }

                var first = _topLevelCommands.FirstOrDefault(item => item.IsEnabled);
                if (first is not null)
                {
                    Keyboard.Focus(first);
                }
            }));
    }

    private void OnClosed(object? sender, RoutedEventArgs e)
    {
        if (!_disposed)
        {
            CompleteClose();
        }
    }

    private void CompleteClose()
    {
        if (_disposed || _closeHandled)
        {
            return;
        }

        _closeHandled = true;
        _platform.Release();

        if (!Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished)
        {
            Dispatcher.BeginInvoke(
                DispatcherPriority.Background,
                new Action(() =>
                {
                    if (!_disposed && !IsOpen)
                    {
                        _refresh.MenuClosed();
                    }
                }));
        }

        Dismissed?.Invoke(this, EventArgs.Empty);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || !IsOpen || HasOpenSubmenu())
        {
            return;
        }

        CloseMenu();
        e.Handled = true;
    }

    private bool HasOpenSubmenu() =>
        Items.OfType<MenuItem>().Any(item => IsSubmenuOpen(item));

    private static bool IsSubmenuOpen(MenuItem item) =>
        item.IsSubmenuOpen
        || item.Items.OfType<MenuItem>().Any(child => IsSubmenuOpen(child));

    private static void ExecuteSync(ITrayCommandHost host, Action<ITrayCommandHost>? action)
    {
        if (action is null)
        {
            return;
        }

        try
        {
            action(host);
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"QuickProxy tray command failed: {exception}");
        }
    }

    private static async Task ExecuteAsync(
        ITrayCommandHost host,
        TrayMenuEntryKind kind,
        Func<ITrayCommandHost, Task> action)
    {
        try
        {
            await action(host).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"QuickProxy tray command '{kind}' failed: {exception}");
        }
    }

    private static double EffectiveScale(TrayMenuScreenContext screen) =>
        double.IsFinite(screen.DpiScale) && screen.DpiScale > 0.1 ? screen.DpiScale : 1.0;

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
