using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using UiResources = QuickProxy.App.Properties.Resources;
using QuickProxy.App.Services;
using QuickProxy.App.ViewModels;
using ProductVersion = QuickProxy.App.Services.ProductVersion;
using QuickProxy.Core.Contracts;
using Wpf.Ui.Controls;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Key = System.Windows.Input.Key;
using DragEventArgs = System.Windows.DragEventArgs;
using DataFormats = System.Windows.DataFormats;
using DragDropEffects = System.Windows.DragDropEffects;

namespace QuickProxy.App.Views;

/// <summary>
/// The redesigned settings surface: a stable sidebar plus five task pages and a
/// fixed action bar.
/// </summary>
/// <remarks>
/// Closing hides this window; the process and tray stay alive until the explicit
/// tray Exit path succeeds. Navigation, the dirty indicator and every page's
/// command wiring live here because they are pure view concerns; the view model
/// only exposes state and validated operations.
/// </remarks>
public partial class SettingsWindow : FluentWindow
{
    private SettingsViewModel? _boundViewModel;
    private bool _syncingNavigation;
    private bool _allowClose;
    private SettingsPage _currentPage = SettingsPage.Overview;

    /// <summary>
    /// Confirmation surface used for destructive decisions. Defaults to the real
    /// dialog; injectable so the shell can be driven without modal windows.
    /// </summary>
    public IConfirmationService Confirmation { get; set; } = new ConfirmWindowService();

    public SettingsWindow()
    {
        InitializeComponent();
        TitleBrandText.Text = $"{UiResources.AppTitle} v{ProductVersion.Current}";
        Title = TitleBrandText.Text;
        Loaded += OnLoaded;
        Closing += OnClosing;
        DataContextChanged += OnDataContextChanged;
        ApplyNavigationSelection(SettingsPage.Overview, raiseEvent: false);
    }

    /// <summary>Raised when the user accepts discarding unsaved work.</summary>
    private SettingsViewModel? ViewModel => DataContext as SettingsViewModel;

    /// <summary>
    /// Set by the shell before a verified shutdown so the window can actually
    /// close; every other close request only hides it.
    /// </summary>
    public bool AllowClose
    {
        get => _allowClose;
        set => _allowClose = value;
    }

    /// <summary>Opens a specific page; used by in-page cross links and the shell.</summary>
    public void NavigateTo(SettingsPage page) => ApplyNavigationSelection(page, raiseEvent: false);

    private void OnLoaded(object sender, RoutedEventArgs e) => SyncPages();

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_boundViewModel is not null)
        {
            _boundViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _boundViewModel = e.NewValue as SettingsViewModel;

        if (_boundViewModel is not null)
        {
            _boundViewModel.PropertyChanged += OnViewModelPropertyChanged;
        }

        SyncPages();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(SettingsViewModel.IsDirty):
            case nameof(SettingsViewModel.IsSaving):
            case nameof(SettingsViewModel.SuccessMessage):
            case nameof(SettingsViewModel.ErrorMessage):
                SyncActionBar();
                break;

            case nameof(SettingsViewModel.IsSystemUnknown):
            case nameof(SettingsViewModel.IsSystemEnabled):
            case nameof(SettingsViewModel.HasAutoConfiguration):
                SyncStatusCard();
                break;
        }
    }

    private void SyncPages()
    {
        SyncActionBar();
        SyncStatusCard();
        SyncQuickLaunch();

        // The bypass chip list lives on the proxy page; feeding it here keeps it
        // correct for whichever page happens to be shown first.
        SyncBypassList();
        SyncApplicationEditor();
    }

    /// <summary>
    /// The applications page keeps a single always-present editor panel. When no
    /// row is selected the panel must not offer editable or browsing controls, so
    /// the "nothing selected" instruction is the only thing that looks actionable.
    /// </summary>
    private void SyncApplicationEditor()
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        EmptyApplicationsHint.Visibility = viewModel.Applications.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    // ------------------------------------------------------------- navigation --

    private void NavigationList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingNavigation || NavigationList.SelectedItem is not ListBoxItem item)
        {
            return;
        }

        HandleNavigationIntent(PageFromTag(item.Tag));
    }

    private void NavigationFooterList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingNavigation || NavigationFooterList.SelectedItem is null)
        {
            return;
        }

        HandleNavigationIntent(SettingsPage.Startup);
    }

    private void HandleNavigationIntent(SettingsPage page)
    {
        // Switching pages with unsaved edits must not silently drop the draft:
        // the spec asks for the same save/discard choice as closing the window.
        if (ViewModel is { IsDirty: true } && _currentPage != page)
        {
            var outcome = Confirmation.Confirm(
                UiResources.NavUnsavedTitle,
                UiResources.NavUnsavedBody,
                UiResources.NavUnsavedSave,
                UiResources.NavUnsavedDiscard);

            if (outcome == ConfirmationOutcome.Cancel)
            {
                SyncNavHighlight(_currentPage);
                return;
            }

            if (outcome == ConfirmationOutcome.Primary)
            {
                _ = SaveAndStayAsync(page);
                return;
            }

            // Discard: restore the last saved document before leaving the page.
            ViewModel.RevertChanges();
            SyncPages();
        }

        ApplyNavigationSelection(page, raiseEvent: false);
    }

    private async Task SaveAndStayAsync(SettingsPage targetPage)
    {
        if (ViewModel is not { } viewModel)
        {
            ApplyNavigationSelection(targetPage, raiseEvent: false);
            return;
        }

        await SaveAsync(viewModel);
        if (viewModel.HasError)
        {
            // Save failed; keep the user on the current page so they can fix it.
            SyncNavHighlight(_currentPage);
            return;
        }

        ApplyNavigationSelection(targetPage, raiseEvent: false);
    }

    private static SettingsPage PageFromTag(object? tag) => tag switch
    {
        "Proxy" => SettingsPage.Proxy,
        "Applications" => SettingsPage.Applications,
        "Startup" => SettingsPage.Startup,
        _ => SettingsPage.Overview,
    };

    private ListBoxItem PageItem(SettingsPage page) => page switch
    {
        SettingsPage.Proxy => NavProxyItem,
        SettingsPage.Applications => NavApplicationsItem,
        SettingsPage.Startup => NavStartupItem,
        _ => NavOverviewItem,
    };

    private void SyncNavHighlight(SettingsPage page)
    {
        // Programmatic selection must not re-enter HandleNavigationIntent: clearing
        // the footer first fires SelectionChanged while this list still has a stale
        // SelectedItem, which previously left tray "管理常用软件" stuck on Overview.
        _syncingNavigation = true;
        try
        {
            if (page == SettingsPage.Startup)
            {
                NavigationList.SelectedItem = null;
                NavigationFooterList.SelectedItem = NavStartupItem;
            }
            else
            {
                NavigationList.SelectedItem = PageItem(page);
                NavigationFooterList.SelectedItem = null;
            }
        }
        finally
        {
            _syncingNavigation = false;
        }
    }

    private void ApplyNavigationSelection(SettingsPage page, bool raiseEvent)
    {
        _ = raiseEvent;
        _currentPage = page;
        SyncNavHighlight(page);

        // Always flip visibility from the requested page — do not infer it from
        // ListBox selection, which can fail to update when the target is already selected.
        OverviewPage.Visibility = page == SettingsPage.Overview ? Visibility.Visible : Visibility.Collapsed;
        ProxyPage.Visibility = page == SettingsPage.Proxy ? Visibility.Visible : Visibility.Collapsed;
        ApplicationsPage.Visibility = page == SettingsPage.Applications ? Visibility.Visible : Visibility.Collapsed;
        StartupPage.Visibility = page == SettingsPage.Startup ? Visibility.Visible : Visibility.Collapsed;

        // "Add program" only means something on the page that lists programs.
        AddApplicationActionButton.Visibility = page == SettingsPage.Applications
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void GoToProxyPage_Click(object sender, RoutedEventArgs e) => ApplyNavigationSelection(SettingsPage.Proxy, raiseEvent: false);

    private void GoToApplicationsPage_Click(object sender, RoutedEventArgs e) =>
        ApplyNavigationSelection(SettingsPage.Applications, raiseEvent: false);

    // -------------------------------------------------------------- save bar --

    private void SyncActionBar()
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        var dirty = viewModel.IsDirty;
        DirtyDot.Visibility = dirty ? Visibility.Visible : Visibility.Collapsed;
        RevertButton.Visibility = dirty ? Visibility.Visible : Visibility.Collapsed;

        if (viewModel.IsSaving)
        {
            StatusBarText.Text = UiResources.SaveBarSaving;
            StatusBarText.Foreground = (Brush)FindResource("QuickProxy.TextSecondaryBrush");
            StatusBarText.FontWeight = FontWeights.Normal;
            SaveButton.IsEnabled = false;
            return;
        }

        SaveButton.IsEnabled = viewModel.CanSave;

        if (!string.IsNullOrEmpty(viewModel.ErrorMessage))
        {
            StatusBarText.Text = viewModel.ErrorMessage;
            StatusBarText.Foreground = (Brush)FindResource("QuickProxy.DangerBrush");
            StatusBarText.FontWeight = FontWeights.SemiBold;
            return;
        }

        if (!string.IsNullOrEmpty(viewModel.SuccessMessage))
        {
            StatusBarText.Text = viewModel.SuccessMessage;
            StatusBarText.Foreground = (Brush)FindResource("QuickProxy.SuccessBrush");
            StatusBarText.FontWeight = FontWeights.SemiBold;
            return;
        }

        StatusBarText.Text = dirty ? UiResources.SaveBarDirty : string.Empty;
        StatusBarText.Foreground = (Brush)FindResource("QuickProxy.TextSecondaryBrush");
        StatusBarText.FontWeight = FontWeights.SemiBold;
    }

    private async void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        await SaveAsync(viewModel);
    }

    private async Task SaveAsync(SettingsViewModel viewModel)
    {
        SaveButton.IsEnabled = false;
        try
        {
            await viewModel.SaveAsync(CancellationToken.None);
        }
        finally
        {
            SaveButton.IsEnabled = viewModel.CanSave;
            SyncActionBar();
            SyncQuickLaunch();
        }
    }

    private void RevertButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.RevertChanges();
        SyncPages();
    }

    // ------------------------------------------------------------ status card --

    /// <summary>
    /// The status card is the one surface allowed to be loud, and it must switch
    /// its whole palette (not just a dot) per state so "unknown" never reads as
    /// enabled.
    /// </summary>
    private void SyncStatusCard()
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        var (background, foreground, muted, dot) = viewModel switch
        {
            { IsSystemEnabled: true } => (
                "QuickProxy.StatusEnabledBrush",
                "QuickProxy.StatusEnabledForegroundBrush",
                "QuickProxy.StatusEnabledMutedBrush",
                "QuickProxy.StateEnabledDotBrush"),
            { IsSystemDisabled: true } => (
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
        StatusCardLabel.Foreground = (Brush)FindResource(muted);
        StatusCardHeadline.Foreground = (Brush)FindResource(foreground);
        StatusCardAddress.Foreground = (Brush)FindResource(muted);
        StatusCardBadge.Foreground = (Brush)FindResource(foreground);
        StatusCardDot.Fill = (Brush)FindResource(dot);

        SnapshotDot.Fill = (Brush)FindResource(dot);

        MismatchCard.Visibility = viewModel.HasAddressMismatch ? Visibility.Visible : Visibility.Collapsed;
        PacNoticeCard.Visibility = viewModel.HasAutoConfiguration ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SyncQuickLaunch()
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        // Only the first three are surfaced: the panel and overview are quick
        // paths, not a second management list.
        QuickLaunchList.ItemsSource = viewModel.Applications.Take(3).ToArray();
        NoApplicationsHint.Visibility = viewModel.Applications.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void SyncBypassList()
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        BypassList.ItemsSource = viewModel.BypassAddresses;
        NoBypassHint.Visibility = viewModel.BypassAddresses.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    // --------------------------------------------------------- proxy actions --

    private async void ToggleProxyButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        await viewModel.ToggleProxyAsync(CancellationToken.None);
        SyncStatusCard();
    }

    private async void RefreshProxyButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        await viewModel.RefreshSystemStateAsync(CancellationToken.None);
        SyncStatusCard();
    }

    private async void ProbeProxy_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        await viewModel.ProbeProxyAsync(CancellationToken.None);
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

    private async void LaunchApplicationButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: AppEntryEditor editor } || ViewModel is not { } viewModel)
        {
            return;
        }

        await viewModel.LaunchApplicationAsync(editor.ToEntry());
    }

    // ------------------------------------------------------ bypass chip editor --

    private void AddBypassButton_Click(object sender, RoutedEventArgs e) => AddBypass();

    private void NewBypassBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        e.Handled = true;
        AddBypass();
    }

    private void AddBypass()
    {
        if (ViewModel?.AddBypassAddress() == true)
        {
            SyncBypassList();
        }
    }

    private void RemoveBypassButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: NoProxyEntry entry } && ViewModel is { } viewModel &&
            viewModel.RemoveBypassAddress(entry))
        {
            SyncBypassList();
        }
    }

    // ---------------------------------------------------------- application --

    private void AddApplicationButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.AddApplication();
        SyncQuickLaunch();
        SyncBypassList();
    }

    /// <summary>
    /// Accepts files dragged from Explorer. Only file drops are advertised; any
    /// other drag is refused up front so the cursor states it will not be taken.
    /// </summary>
    private void ApplicationsPage_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
        ApplicationsDropOverlay.Visibility = e.Effects == DragDropEffects.Copy
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void ApplicationsPage_DragLeave(object sender, DragEventArgs e) =>
        ApplicationsDropOverlay.Visibility = Visibility.Collapsed;

    private void ApplicationsPage_Drop(object sender, DragEventArgs e)
    {
        ApplicationsDropOverlay.Visibility = Visibility.Collapsed;
        e.Handled = true;

        if (ViewModel is not { } viewModel ||
            e.Data.GetData(DataFormats.FileDrop) is not string[] paths)
        {
            return;
        }

        e.Effects = DragDropEffects.Copy;
        if (viewModel.AddDroppedExecutables(paths) > 0)
        {
            // Keep the derived lists in step with the rows the drop created.
            SyncQuickLaunch();
            SyncBypassList();
        }
    }

    private void RemoveApplicationButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel || viewModel.SelectedApplication is not { } selected)
        {
            return;
        }

        viewModel.RemoveApplication(selected);
        SyncQuickLaunch();
        SyncBypassList();
    }

    private void BrowseExecutableButton_Click(object sender, RoutedEventArgs e) => ViewModel?.BrowseExecutable(this);

    private void BrowseWorkingDirectoryButton_Click(object sender, RoutedEventArgs e) =>
        ViewModel?.BrowseWorkingDirectory(this);

    private void VerifyPathButton_Click(object sender, RoutedEventArgs e) => ViewModel?.VerifySelectedExecutable();

    private void CreateDesktopShortcut_Click(object sender, RoutedEventArgs e) =>
        ViewModel?.CreateDesktopShortcut();

    private void CreateStartMenuShortcut_Click(object sender, RoutedEventArgs e) =>
        ViewModel?.CreateStartMenuShortcut();

    private void MoveUpButton_Click(object sender, RoutedEventArgs e) => ViewModel?.MoveSelectedUp();

    private void MoveDownButton_Click(object sender, RoutedEventArgs e) => ViewModel?.MoveSelectedDown();

    // ----------------------------------------------------------------- closing --

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose)
        {
            return;
        }

        // Unsaved work must not vanish silently: save or discard. Cancel is only
        // reachable from test stubs; the real dialog has no cancel control.
        if (ViewModel is { IsDirty: true } viewModel)
        {
            var outcome = Confirmation.Confirm(
                UiResources.SaveBarDiscardTitle,
                UiResources.SaveBarDiscardBody,
                UiResources.SaveBarDiscardSaveAndClose,
                UiResources.SaveBarDiscardChanges);

            if (outcome == ConfirmationOutcome.Cancel)
            {
                e.Cancel = true;
                return;
            }

            if (outcome == ConfirmationOutcome.Primary)
            {
                // "Save and close" only closes once the save actually succeeded.
                e.Cancel = true;
                _ = SaveAndCloseAsync(viewModel);
                return;
            }

            // Discard: restore saved state so reopening the window is clean.
            viewModel.RevertChanges();
            SyncPages();
        }

        e.Cancel = true;
        Hide();
    }

    private async Task SaveAndCloseAsync(SettingsViewModel viewModel)
    {
        await SaveAsync(viewModel);
        if (viewModel.HasError)
        {
            return;
        }

        _allowClose = true;
        Hide();
    }
}