using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using QuickProxy.App.Models;
using QuickProxy.App.Properties;
using QuickProxy.App.Services;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.ViewModels;

/// <summary>
/// Presentation model for the tray quick panel.
/// </summary>
/// <remarks>
/// This is deliberately a separate, smaller model than
/// <see cref="TrayMenuViewModel"/>: the panel shows more per row than a menu item
/// can, and it must not become a second source of truth for proxy state. It is
/// rebuilt from the same <see cref="TrayMenuViewModel"/> the tray icon uses, so
/// the panel, the icon and the settings page can never disagree about what the
/// last real reading was.
/// </remarks>
public sealed class QuickPanelViewModel : INotifyPropertyChanged
{
    /// <summary>Quick launch is capped so the panel stays a glance, not a list.</summary>
    public const int MaxQuickApplications = 3;

    private readonly TrayMenuViewModel _menu;
    private readonly ISettingsShell? _shell;
    private readonly List<QuickPanelApplication> _applications = [];

    public QuickPanelViewModel(
        TrayMenuViewModel menu,
        ISettingsShell? shell = null,
        IApplicationIconProvider? iconProvider = null)
    {
        ArgumentNullException.ThrowIfNull(menu);

        _menu = menu;
        _shell = shell;
        iconProvider ??= new ExecutableIconProvider();

        foreach (var application in menu.Applications.Take(MaxQuickApplications))
        {
            _applications.Add(new QuickPanelApplication(application, iconProvider));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ProxyMenuState State => _menu.State;

    public bool IsUnknown => _menu.IsUnknown;

    public bool IsEnabled => State == ProxyMenuState.Enabled;

    public bool IsDisabled => State == ProxyMenuState.Disabled;

    public string StateText => _menu.StateText;

    /// <summary>Actual address; the unknown state never shows a stale address as primary.</summary>
    public string AddressText => _menu.State == ProxyMenuState.Unknown
        ? Resources.PromptEmptyAddress
        : string.IsNullOrEmpty(_menu.ActualServer)
            ? Resources.ProxyEmptyAddressValue
            : _menu.ActualServer;

    public string ToggleText => _menu.ToggleText;

    public bool HasAutoConfiguration => _menu.HasAutoConfiguration;

    /// <summary>Badge wording for the status card, aligned with the settings status card.</summary>
    public string BadgeText => State switch
    {
        ProxyMenuState.Enabled => Resources.PanelBadgeConnected,
        ProxyMenuState.Disabled => Resources.PanelBadgeClosed,
        _ => Resources.PanelBadgeUnknown,
    };

    public string Subtitle => State switch
    {
        ProxyMenuState.Enabled => Resources.PanelSubtitleMac,
        ProxyMenuState.Disabled => Resources.ProxyStateDisabled,
        _ => Resources.ProxyStateUnknown,
    };

    public IReadOnlyList<QuickPanelApplication> Applications => _applications;

    public bool HasApplications => _applications.Count > 0;

    public bool HasMoreApplications => _menu.Applications.Count > _applications.Count;

    /// <summary>True when any saved application exists but none is shown as quick.</summary>
    public bool IsEmpty => _applications.Count == 0;

    public Task ToggleProxyAsync(CancellationToken cancellationToken = default) =>
        _shell?.ToggleProxyAsync(cancellationToken) ?? Task.CompletedTask;

    public Task RefreshAsync(CancellationToken cancellationToken = default) =>
        _shell?.RefreshProxyStateAsync(cancellationToken) ?? Task.CompletedTask;

    public Task LaunchAsync(QuickPanelApplication application)
    {
        ArgumentNullException.ThrowIfNull(application);
        return LaunchAsync(application.Entry);
    }

    public Task LaunchAsync(AppEntry entry) => _shell?.LaunchApplicationAsync(entry) ?? Task.CompletedTask;

    public Task CopyCommandAsync(ShellKind shellKind) => _shell?.CopyCommandAsync(shellKind) ?? Task.CompletedTask;

    /// <summary>Opens the full settings shell on the requested page.</summary>
    public void OpenSettings(SettingsPage page) => _shell?.ShowSettings(page);

    /// <summary>Runs the shell's verified exit sequence.</summary>
    public Task RequestExitAsync(CancellationToken cancellationToken = default) =>
        _shell?.RequestExitAsync(cancellationToken) ?? Task.CompletedTask;

    /// <summary>
    /// First text element of a display name, used for the row monogram.
    /// Culture-aware so surrogate pairs and combining marks stay intact.
    /// </summary>
    internal static string FirstTextElement(string? name)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return Resources.AppInitialFallback;
        }

        var enumerator = System.Globalization.StringInfo.GetTextElementEnumerator(trimmed);
        return enumerator.MoveNext()
            ? enumerator.GetTextElement().ToUpperInvariant()
            : Resources.AppInitialFallback;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

/// <summary>
/// A quick-launch row: the saved entry plus the presentation facts the panel
/// shows. Keeping the monogram here means the panel template stays declarative
/// and cannot render an empty avatar column for a one-character name.
/// </summary>
public sealed class QuickPanelApplication
{
    public QuickPanelApplication(AppEntry entry, IApplicationIconProvider? iconProvider = null)
    {
        ArgumentNullException.ThrowIfNull(entry);

        Entry = entry;
        Initial = QuickPanelViewModel.FirstTextElement(entry.Name);
        Icon = TryGetIcon(entry.ExecutablePath, iconProvider);
    }

    public AppEntry Entry { get; }

    public string DisplayName => Entry.Name;

    /// <summary>Single glyph used by the row's avatar tile.</summary>
    public string Initial { get; }

    /// <summary>Program icon when extraction succeeds; otherwise null.</summary>
    public object? Icon { get; }

    public bool HasIcon => Icon is not null;

    private static object? TryGetIcon(string executablePath, IApplicationIconProvider? iconProvider)
    {
        if (iconProvider is null || string.IsNullOrWhiteSpace(executablePath))
        {
            return null;
        }

        try
        {
            return iconProvider.GetIcon(executablePath);
        }
        catch (Exception exception) when (exception is
            IOException or
            UnauthorizedAccessException or
            ArgumentException or
            NotSupportedException or
            System.Runtime.InteropServices.ExternalException)
        {
            return null;
        }
    }
}