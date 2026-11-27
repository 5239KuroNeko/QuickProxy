using QuickProxy.App.Models;
using QuickProxy.App.Services;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Tests.Services;

public sealed class TrayMenuRefreshBufferTests
{
    [Fact]
    public void UpdateWhileMenuOpenAppliesOnlyNewestModelAfterClose()
    {
        var menuOpen = true;
        var applied = new List<TrayMenuViewModel>();
        var queue = new TrayMenuRefreshBuffer(applied.Add, () => menuOpen);
        var first = Menu("First");
        var second = Menu("Second");

        queue.Publish(first);
        queue.Publish(second);

        Assert.Empty(applied);

        menuOpen = false;
        queue.MenuClosed();

        Assert.Same(second, Assert.Single(applied));
    }

    [Fact]
    public void ReopeningWithoutAnotherUpdateKeepsLatestModel()
    {
        var menuOpen = false;
        var applied = new List<TrayMenuViewModel>();
        var queue = new TrayMenuRefreshBuffer(applied.Add, () => menuOpen);
        var first = Menu("First");
        var second = Menu("Second");

        queue.Publish(first);
        Assert.Same(first, Assert.Single(applied));

        menuOpen = true;
        queue.Publish(second);
        Assert.Single(applied);

        menuOpen = false;
        queue.MenuClosed();
        Assert.Same(second, applied[^1]);

        // Reopening without a further update must already present the newest
        // state/apps; closing an unchanged menu must not rebuild it.
        menuOpen = true;
        Assert.Same(second, applied[^1]);
        menuOpen = false;
        queue.MenuClosed();
        Assert.Equal(2, applied.Count);
    }

    [Fact]
    public void UpdatesWhileOpenCoalesceToOneRebuild()
    {
        var menuOpen = true;
        var applied = new List<TrayMenuViewModel>();
        var queue = new TrayMenuRefreshBuffer(applied.Add, () => menuOpen);
        var first = Menu("First");
        var second = Menu("Second");
        var third = Menu("Third");

        queue.Publish(first);
        queue.Publish(second);
        queue.Publish(third);

        menuOpen = false;
        queue.MenuClosed();

        Assert.Same(third, Assert.Single(applied));
        Assert.Equal(0, queue.PendingCountForTest);
    }

    [Fact]
    public void UpdateAfterCloseAppliesImmediately()
    {
        var menuOpen = true;
        var applied = new List<TrayMenuViewModel>();
        var queue = new TrayMenuRefreshBuffer(applied.Add, () => menuOpen);
        var first = Menu("First");

        queue.Publish(first);
        menuOpen = false;
        queue.MenuClosed();
        Assert.Same(first, Assert.Single(applied));

        var second = Menu("Second");
        queue.Publish(second);
        Assert.Same(second, applied[^1]);
        Assert.Equal(2, applied.Count);
    }

    [Fact]
    public void CloseWithoutPendingRebuildDoesNotApplyAnything()
    {
        var menuOpen = false;
        var applied = new List<TrayMenuViewModel>();
        var queue = new TrayMenuRefreshBuffer(applied.Add, () => menuOpen);

        menuOpen = true;
        menuOpen = false;
        queue.MenuClosed();

        Assert.Empty(applied);
        Assert.Equal(0, queue.PendingCountForTest);
    }

    [Fact]
    public void ClosedEventIsAuthoritativeEvenWhileVisibilityFlagLags()
    {
        var menuOpen = true;
        var applied = new List<TrayMenuViewModel>();
        var queue = new TrayMenuRefreshBuffer(applied.Add, () => menuOpen);
        var newest = Menu("Newest");

        queue.Publish(newest);
        Assert.Empty(applied);

        // WinForms raises Closed when the drop-down is gone; the buffer trusts that
        // signal (the Visible flag can lag) and installs the newest model.
        queue.MenuClosed();
        Assert.Same(newest, Assert.Single(applied));
        Assert.Equal(0, queue.PendingCountForTest);
    }

    private static TrayMenuViewModel Menu(string applicationName) =>
        new(
            new AppConfig(
                1,
                "http://127.0.0.1:7890",
                [
                    new AppEntry(
                        Guid.NewGuid(),
                        applicationName,
                        $"C:\\Apps\\{applicationName}.exe",
                        string.Empty,
                        null),
                ]),
            new ProxySnapshot(false, "127.0.0.1:7890", false));
}
