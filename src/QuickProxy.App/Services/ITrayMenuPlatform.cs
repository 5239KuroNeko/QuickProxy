using System.Windows;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;

namespace QuickProxy.App.Services;

/// <summary>
/// Screen/foreground details for a tray popup. Coordinates are physical pixels
/// from Win32; <see cref="DpiScale"/> converts the popup's WPF DIP size to that
/// monitor's device pixels. Tests replace this with a visible off-screen anchor
/// so no real notification-area icon or foreground manipulation is needed.
/// </summary>
internal readonly record struct TrayMenuScreenContext(
    Point Cursor,
    Rect WorkArea,
    double DpiScale);

/// <summary>
/// Owns the hidden foreground anchor that makes a tray popup dismiss correctly
/// when the user clicks outside it. The placement target must live in a real
/// PresentationSource.
/// </summary>
internal interface ITrayMenuPlatform : IDisposable
{
    FrameworkElement PlacementTarget { get; }

    TrayMenuScreenContext Prepare();

    void Release();
}
