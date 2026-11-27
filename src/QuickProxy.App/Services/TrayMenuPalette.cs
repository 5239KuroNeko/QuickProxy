using System.Windows;
using System.Windows.Media;
using QuickProxy.App.Models;
using Application = System.Windows.Application;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using SystemColors = System.Windows.SystemColors;

namespace QuickProxy.App.Services;

/// <summary>
/// Brushes for the tray menu. Normal mode inherits the current WPF-UI application
/// theme; high contrast deliberately uses the Windows system palette instead of
/// forcing the app's dark/light colors.
/// </summary>
internal sealed record TrayMenuPalette(
    Brush Surface,
    Brush Border,
    Brush Text,
    Brush SecondaryText,
    Brush DisabledText,
    Brush Hover,
    Brush HoverText,
    Brush Separator,
    Brush Check,
    Brush Success,
    Brush Caution)
{
    public static TrayMenuPalette Create(bool highContrast) =>
        highContrast
            ? new TrayMenuPalette(
                SystemColors.WindowBrush,
                SystemColors.WindowFrameBrush,
                SystemColors.WindowTextBrush,
                SystemColors.GrayTextBrush,
                SystemColors.GrayTextBrush,
                SystemColors.HighlightBrush,
                SystemColors.HighlightTextBrush,
                SystemColors.WindowFrameBrush,
                SystemColors.WindowTextBrush,
                SystemColors.HotTrackBrush,
                SystemColors.WindowTextBrush)
            : new TrayMenuPalette(
                Find("ContextMenuBackground", Color.FromRgb(0x2C, 0x2C, 0x2C)),
                Find("ContextMenuBorderBrush", Color.FromArgb(0x33, 0x00, 0x00, 0x00)),
                Find("ContextMenuForeground", Color.FromRgb(0xFF, 0xFF, 0xFF)),
                Find("TextFillColorSecondaryBrush", Color.FromRgb(0xC5, 0xC5, 0xC5)),
                Find("TextFillColorDisabledBrush", Color.FromRgb(0x8A, 0x8A, 0x8A)),
                Find("SubtleFillColorSecondaryBrush", Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)),
                Find("ContextMenuForeground", Color.FromRgb(0xFF, 0xFF, 0xFF)),
                Find("ControlStrokeColorDefaultBrush", Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
                Find("SystemFillColorSuccessBrush", Color.FromRgb(0x6C, 0xCB, 0x5F)),
                Find("SystemFillColorSuccessBrush", Color.FromRgb(0x6C, 0xCB, 0x5F)),
                Find("SystemFillColorCautionBrush", Color.FromRgb(0xFC, 0xE1, 0x00)));

    public Brush StatusBrush(ProxyMenuState state) =>
        state switch
        {
            ProxyMenuState.Enabled => Success,
            ProxyMenuState.Disabled => SecondaryText,
            _ => Caution,
        };

    private static Brush Find(string key, Color fallback)
    {
        if (Application.Current?.TryFindResource(key) is Brush brush)
        {
            return brush;
        }

        var solid = new SolidColorBrush(fallback);
        solid.Freeze();
        return solid;
    }
}
