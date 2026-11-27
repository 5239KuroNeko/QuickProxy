using System.Windows;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;
using Size = System.Windows.Size;

namespace QuickProxy.App.Services;

/// <summary>
/// Computes a physically screen-clamped popup offset. The platform's hidden
/// anchor is placed exactly at the cursor in physical pixels; the returned point
/// is in WPF DIPs relative to that anchor, which is what a custom popup placement
/// callback expects. Keeping this conversion in one function avoids mixing
/// screen pixels, DIPs and taskbar/work-area coordinates.
/// </summary>
internal static class TrayMenuPositioner
{
    private const double MinimumDpiScale = 0.1;

    public static Point Calculate(
        Point cursorPixels,
        Rect workAreaPixels,
        double dpiScale,
        Size popupSize)
    {
        var scale = double.IsFinite(dpiScale) && dpiScale > MinimumDpiScale
            ? dpiScale
            : 1.0;
        var width = Math.Max(0, popupSize.Width) * scale;
        var height = Math.Max(0, popupSize.Height) * scale;

        var left = cursorPixels.X - width;
        if (width >= workAreaPixels.Width)
        {
            left = workAreaPixels.Left;
        }
        else
        {
            left = Math.Max(workAreaPixels.Left, Math.Min(left, workAreaPixels.Right - width));
        }

        var top = Math.Min(cursorPixels.Y, workAreaPixels.Bottom) - height;
        if (height >= workAreaPixels.Height)
        {
            top = workAreaPixels.Top;
        }
        else
        {
            top = Math.Max(workAreaPixels.Top, Math.Min(top, workAreaPixels.Bottom - height));
        }

        return new Point(
            (left - cursorPixels.X) / scale,
            (top - cursorPixels.Y) / scale);
    }
}
