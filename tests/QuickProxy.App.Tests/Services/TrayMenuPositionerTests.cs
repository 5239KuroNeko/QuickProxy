using System.Windows;
using QuickProxy.App.Services;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;
using Size = System.Windows.Size;

namespace QuickProxy.App.Tests.Services;

public sealed class TrayMenuPositionerTests
{
    [Fact]
    public void TaskbarCursorAt150PercentKeepsPopupInsideWorkArea()
    {
        var result = TrayMenuPositioner.Calculate(
            new Point(1910, 1075),
            new Rect(0, 0, 1920, 1040),
            1.5,
            new Size(300, 400));

        Assert.Equal(-300, result.X, 6);
        Assert.Equal(-423.3333333333, result.Y, 6);
        AssertWithinWorkArea(new Point(1910, 1075), new Rect(0, 0, 1920, 1040), 1.5, new Size(300, 400), result);
    }

    [Fact]
    public void NegativeMonitorCoordinatesArePreserved()
    {
        var result = TrayMenuPositioner.Calculate(
            new Point(-10, 1035),
            new Rect(-1920, 0, 1920, 1040),
            1.0,
            new Size(300, 400));

        Assert.Equal(-300, result.X, 6);
        Assert.Equal(-400, result.Y, 6);
        AssertWithinWorkArea(
            new Point(-10, 1035),
            new Rect(-1920, 0, 1920, 1040),
            1.0,
            new Size(300, 400),
            result);
    }

    [Fact]
    public void CursorNearTopLeftClampsPopupToWorkArea()
    {
        var result = TrayMenuPositioner.Calculate(
            new Point(5, 5),
            new Rect(0, 0, 1920, 1040),
            1.0,
            new Size(300, 400));

        Assert.Equal(-5, result.X, 6);
        Assert.Equal(-5, result.Y, 6);
    }

    [Fact]
    public void InvalidDpiFallsBackTo96DpiMath()
    {
        var invalid = TrayMenuPositioner.Calculate(
            new Point(100, 100),
            new Rect(0, 0, 1920, 1040),
            double.NaN,
            new Size(300, 400));
        var normal = TrayMenuPositioner.Calculate(
            new Point(100, 100),
            new Rect(0, 0, 1920, 1040),
            1.0,
            new Size(300, 400));

        Assert.Equal(normal, invalid);
    }

    [Fact]
    public void PopupLargerThanWorkAreaAnchorsAtItsOriginInsteadOfGoingOffscreenLeft()
    {
        var result = TrayMenuPositioner.Calculate(
            new Point(90, 90),
            new Rect(0, 0, 100, 100),
            1.0,
            new Size(200, 200));

        Assert.Equal(-90, result.X, 6);
        Assert.Equal(-90, result.Y, 6);
    }

    private static void AssertWithinWorkArea(
        Point cursor,
        Rect workArea,
        double dpiScale,
        Size popupSize,
        Point offset)
    {
        var left = cursor.X + (offset.X * dpiScale);
        var top = cursor.Y + (offset.Y * dpiScale);
        Assert.True(left >= workArea.Left - 0.001);
        Assert.True(left + (popupSize.Width * dpiScale) <= workArea.Right + 0.001);
        Assert.True(top >= workArea.Top - 0.001);
        Assert.True(top + (popupSize.Height * dpiScale) <= workArea.Bottom + 0.001);
    }
}
