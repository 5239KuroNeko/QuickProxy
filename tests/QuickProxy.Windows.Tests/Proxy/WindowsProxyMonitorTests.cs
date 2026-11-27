using QuickProxy.Windows.Proxy;

namespace QuickProxy.Windows.Tests.Proxy;

public sealed class WindowsProxyMonitorTests
{
    [Fact]
    public void StartIsIdempotentAndForwardsNotifierChanges()
    {
        var notifier = new FakeChangeNotifier();
        var timers = new ManualTimerFactory();
        using var monitor = new WindowsProxyMonitor(
            notifier,
            WindowsProxyMonitor.DefaultFallbackInterval,
            timers.Create);
        var changes = 0;
        monitor.Changed += (_, _) => changes++;

        monitor.Start();
        monitor.Start();
        notifier.Emit();

        Assert.Equal(1, notifier.StartCount);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void FallbackTimerUsesFiveSecondsAndRaisesChanged()
    {
        var notifier = new FakeChangeNotifier();
        var timers = new ManualTimerFactory();
        using var monitor = new WindowsProxyMonitor(
            notifier,
            WindowsProxyMonitor.DefaultFallbackInterval,
            timers.Create);
        var changes = 0;
        monitor.Changed += (_, _) => changes++;

        monitor.Start();
        var timer = Assert.Single(timers.Timers);
        timer.Fire();
        timer.Fire();

        Assert.Equal(TimeSpan.FromSeconds(5), timers.Interval);
        Assert.Equal(TimeSpan.FromSeconds(5), WindowsProxyMonitor.DefaultFallbackInterval);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void DisposeStopsCallbacksAndReleasesResources()
    {
        var notifier = new FakeChangeNotifier();
        var timers = new ManualTimerFactory();
        var monitor = new WindowsProxyMonitor(
            notifier,
            WindowsProxyMonitor.DefaultFallbackInterval,
            timers.Create);
        var changes = 0;
        monitor.Changed += (_, _) => changes++;
        monitor.Start();

        monitor.Dispose();
        notifier.Emit();
        Assert.Single(timers.Timers).Fire();

        Assert.Equal(0, changes);
        Assert.True(notifier.Disposed);
        Assert.True(Assert.Single(timers.Timers).Disposed);
    }

    [Fact]
    public void DisposeWithoutStartReleasesNotifier()
    {
        var notifier = new FakeChangeNotifier();
        var timers = new ManualTimerFactory();
        var monitor = new WindowsProxyMonitor(
            notifier,
            WindowsProxyMonitor.DefaultFallbackInterval,
            timers.Create);

        monitor.Dispose();

        Assert.True(notifier.Disposed);
        Assert.Empty(timers.Timers);
    }

    [Fact]
    public void ThrowingSubscriberDoesNotEscapeNotifierCallback()
    {
        var notifier = new FakeChangeNotifier();
        var timers = new ManualTimerFactory();
        using var monitor = new WindowsProxyMonitor(
            notifier,
            WindowsProxyMonitor.DefaultFallbackInterval,
            timers.Create);
        monitor.Changed += (_, _) => throw new InvalidOperationException("subscriber failed");
        monitor.Start();

        notifier.Emit();
        Assert.Single(timers.Timers).Fire();
    }

    [Fact]
    public void NotifierStartFailureKeepsFallbackAndRetriesWithoutDuplicateSubscription()
    {
        var notifier = new FakeChangeNotifier
        {
            StartException = new IOException("native watcher could not start"),
        };
        var timers = new ManualTimerFactory();
        using var monitor = new WindowsProxyMonitor(
            notifier,
            WindowsProxyMonitor.DefaultFallbackInterval,
            timers.Create);
        var failures = new List<Exception>();
        var changes = 0;
        monitor.MonitoringFailed += failures.Add;
        monitor.Changed += (_, _) => changes++;

        monitor.Start();

        var failure = Assert.Single(failures);
        Assert.IsType<IOException>(failure);
        Assert.Equal(1, notifier.StartCount);
        Assert.Equal(1, notifier.ChangedSubscriberCount);
        var timer = Assert.Single(timers.Timers);
        timer.Fire();
        Assert.Equal(1, changes);

        monitor.Start();

        Assert.Equal(2, notifier.StartCount);
        Assert.Single(timers.Timers);
        Assert.Equal(1, notifier.ChangedSubscriberCount);
        notifier.Emit();
        Assert.Equal(2, changes);
    }

    [Fact]
    public void TimerFactoryFailureUnwindsSubscriptionAndAllowsRetry()
    {
        var notifier = new FakeChangeNotifier();
        var timers = new ManualTimerFactory
        {
            CreateException = new InvalidOperationException("timer could not start"),
        };
        using var monitor = new WindowsProxyMonitor(
            notifier,
            WindowsProxyMonitor.DefaultFallbackInterval,
            timers.Create);
        var changes = 0;
        monitor.Changed += (_, _) => changes++;

        Assert.Throws<InvalidOperationException>(monitor.Start);

        Assert.Equal(0, notifier.StartCount);
        Assert.Equal(0, notifier.ChangedSubscriberCount);
        Assert.Empty(timers.Timers);

        monitor.Start();
        notifier.Emit();

        Assert.Equal(1, notifier.StartCount);
        Assert.Equal(1, notifier.ChangedSubscriberCount);
        Assert.Single(timers.Timers);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void RuntimeNotifierFailureIsForwardedAsMonitoringFailed()
    {
        var notifier = new FakeChangeNotifier();
        var timers = new ManualTimerFactory();
        using var monitor = new WindowsProxyMonitor(
            notifier,
            WindowsProxyMonitor.DefaultFallbackInterval,
            timers.Create);
        var failures = new List<Exception>();
        monitor.MonitoringFailed += failures.Add;
        monitor.Start();

        var failure = new IOException("registry key disappeared");
        notifier.Fail(failure);

        Assert.Same(failure, Assert.Single(failures));
    }

    [Fact]
    public void DisposeDetachesNotifierFailures()
    {
        var notifier = new FakeChangeNotifier();
        var timers = new ManualTimerFactory();
        var monitor = new WindowsProxyMonitor(
            notifier,
            WindowsProxyMonitor.DefaultFallbackInterval,
            timers.Create);
        monitor.Start();

        monitor.Dispose();

        Assert.Equal(0, notifier.FailedSubscriberCount);
        Assert.Equal(0, notifier.ChangedSubscriberCount);
    }
}
