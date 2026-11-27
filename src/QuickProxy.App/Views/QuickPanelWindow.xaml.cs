using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using QuickProxy.App.Models;
using QuickProxy.App.Properties;
using QuickProxy.App.Services;
using QuickProxy.App.ViewModels;
using QuickProxy.Core.Contracts;
using Wpf.Ui.Controls;
using Brush = System.Windows.Media.Brush;
using Key = System.Windows.Input.Key;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Point = System.Windows.Point;

namespace QuickProxy.App.Views;

/// <summary>
/// The tray quick panel.
/// </summary>
/// <remarks>
/// <para>
/// Opening this window is a pure presentation action: it never reads or writes
/// the system proxy. The only path that changes the machine's network state is
/// the explicit primary button, whose caption always names the action.
/// </para>
/// <para>
/// The panel is a borderless popup anchored near the notification area. It
/// closes on deactivation, Esc, or the close affordance, which matches how a
/// tray flyout is expected to behave without hijacking focus permanently.
/// </para>
/// </remarks>
public partial class QuickPanelWindow : FluentWindow
{
    private QuickPanelViewModel? _boundViewModel;
    private bool _allowClose;

    public QuickPanelWindow()
    {
        InitializeComponent();
        Deactivated += OnDeactivated;
        DataContextChanged += OnDataContextChanged;
        PreviewKeyDown += OnPreviewKeyDown;
    }

    /// <summary>Raised after the panel closes so the tray can release its anchor.</summary>
    public event EventHandler? PanelDismissed;

    /// <summary>
    /// Set while the shell is shutting down so the real close is allowed. Every
    /// other close request only hides the panel.
    /// </summary>
    public bool AllowClose
    {
        get => _allowClose;
        set
        {
            _allowClose = value;
            if (value)
            {
                Close();
            }
        }
    }

    private QuickPanelViewModel? ViewModel => DataContext as QuickPanelViewModel;

    /// <summary>Rebuilds the panel from the newest state and shows it at a screen point.</summary>
    public void ShowPanel(QuickPanelViewModel viewModel, Point screenPoint)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        DataContext = viewModel;
        ApplyStatusPalette();
        ApplyApplicationList();

        // The window is measured before placement so it can be kept on-screen
        // rather than clipped by the taskbar edge.
        Show();
        UpdateLayout();
        Reposition(screenPoint);
        Activate();
    }

    /// <summary>Applies a newer model without recreating the window.</summary>
    public void UpdatePanel(QuickPanelViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        DataContext = viewModel;
        if (!IsVisible)
        {
            return;
        }

        ApplyStatusPalette();
        ApplyApplicationList();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_boundViewModel is not null)
        {
            _boundViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _boundViewModel = e.NewValue as QuickPanelViewModel;

        if (_boundViewModel is not null)
        {
            _boundViewModel.PropertyChanged += OnViewModelPropertyChanged;
        }

        ApplyStatusPalette();
        ApplyApplicationList();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(QuickPanelViewModel.State):
            case nameof(QuickPanelViewModel.IsUnknown):
            case nameof(QuickPanelViewModel.HasAutoConfiguration):
            case nameof(QuickPanelViewModel.AddressText):
            case nameof(QuickPanelViewModel.ToggleText):
            case nameof(QuickPanelViewModel.BadgeText):
            case nameof(QuickPanelViewModel.Subtitle):
                ApplyStatusPalette();
                break;

            case nameof(QuickPanelViewModel.Applications):
                ApplyApplicationList();
                break;
        }
    }

    /// <summary>
    /// Switches the whole card palette per state. "Unknown" must never inherit
    /// the enabled colours, because that is precisely the confusion the redesign
    /// is fixing.
    /// </summary>
    private void ApplyStatusPalette()
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        var (background, foreground, muted, dot) = viewModel.State switch
        {
            ProxyMenuState.Enabled => (
                "QuickProxy.StatusEnabledBrush",
                "QuickProxy.StatusEnabledForegroundBrush",
                "QuickProxy.StatusEnabledMutedBrush",
                "QuickProxy.StateEnabledDotBrush"),
            ProxyMenuState.Disabled => (
                "QuickProxy.StatusDisabledBrush",
                "QuickProxy.StatusDisabledForegroundBrush",
                "QuickProxy.StatusDisabledMutedBrush",
                "QuickProxy.StateDisabledDotBrush"),
            _ => (
                "QuickProxy.StatusUnknownBrush",
                "QuickProxy.StatusUnknownForegroundBrush",
                "QuickProxy.StatusUnknownMutedBrush",
                "QuickProxy.StateUnknownDotBrush"),
        };

        StatusCard.Background = (Brush)FindResource(background);
        StatusLabel.Foreground = (Brush)FindResource(muted);
        StatusHeadline.Foreground = (Brush)FindResource(foreground);
        StatusAddress.Foreground = (Brush)FindResource(muted);
        StatusBadge.Foreground = (Brush)FindResource(foreground);
        StatusDot.Fill = (Brush)FindResource(dot);

        PacNotice.Visibility = viewModel.HasAutoConfiguration ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ApplyApplicationList()
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        ApplicationList.ItemsSource = viewModel.Applications;
        NoApplicationsHint.Visibility = viewModel.HasApplications ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Reposition(Point screenPoint)
    {
        var workArea = SystemParameters.WorkArea;
        var width = ActualWidth > 0 ? ActualWidth : Width;
        var height = ActualHeight > 0 ? ActualHeight : 480;

        // Anchor above the notification area, right-aligned like a tray flyout,
        // then clamp so a small screen or high DPI never pushes it off-screen.
        var left = Math.Clamp(screenPoint.X - width, workArea.Left + 8, Math.Max(workArea.Left + 8, workArea.Right - width - 8));
        var top = Math.Clamp(screenPoint.Y - height - 8, workArea.Top + 8, Math.Max(workArea.Top + 8, workArea.Bottom - height - 8));

        Left = left;
        Top = top;
    }

    private void OnDeactivated(object? sender, EventArgs e)
    {
        if (!_allowClose && IsVisible)
        {
            Dismiss();
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
        {
            return;
        }

        e.Handled = true;
        Dismiss();
    }

    private void Dismiss()
    {
        Hide();
        PanelDismissed?.Invoke(this, EventArgs.Empty);
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Dismiss();

    private void HeaderArea_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        // Drag by the header, like a real flyout. A failed drag is harmless.
        if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed)
        {
            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
                // The button was released before the drag started.
            }
        }
    }

    private async void ToggleButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        await viewModel.ToggleProxyAsync(CancellationToken.None);
    }

    private async void LaunchButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: QuickPanelApplication application } && ViewModel is { } viewModel)
        {
            await viewModel.LaunchAsync(application);
        }
    }

    private async void CopyPowerShell_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel)
        {
            await viewModel.CopyCommandAsync(ShellKind.PowerShell);
        }
    }

    private async void CopyCmd_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel)
        {
            await viewModel.CopyCommandAsync(ShellKind.Cmd);
        }
    }

    private async void CopyGitBash_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel)
        {
            await viewModel.CopyCommandAsync(ShellKind.GitBash);
        }
    }

    private void ManageApplications_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.OpenSettings(SettingsPage.Applications);
        Dismiss();
    }
}
