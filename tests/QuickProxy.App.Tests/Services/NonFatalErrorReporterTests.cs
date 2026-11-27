using QuickProxy.App.Services;
using QuickProxy.App.Tests.Fakes;

namespace QuickProxy.App.Tests.Services;

public sealed class NonFatalErrorReporterTests
{
    [Fact]
    public void ReportOnceEmitsSingleWarningPerKey()
    {
        var notifier = new RecordingNotifier();
        var reporter = new NonFatalErrorReporter(
            notifier,
            new ImmediateDispatcher(),
            () => DateTimeOffset.UnixEpoch);

        reporter.ReportOnce("monitor", "monitor degraded");
        reporter.ReportOnce("monitor", "monitor degraded again");

        Assert.Single(notifier.Messages);
        Assert.Equal(UserNotificationKind.Warning, notifier.Messages[0].Kind);
    }

    [Fact]
    public void ThrottledReportEmitsAfterInterval()
    {
        var clock = new MutableClock();
        var notifier = new RecordingNotifier();
        var reporter = new NonFatalErrorReporter(notifier, new ImmediateDispatcher(), clock.Read);
        var throttle = TimeSpan.FromSeconds(5);

        reporter.Report("read", "read failed", UserNotificationKind.Error, throttle);
        clock.Advance(TimeSpan.FromSeconds(4));
        reporter.Report("read", "read failed", UserNotificationKind.Error, throttle);
        Assert.Single(notifier.Messages);

        clock.Advance(TimeSpan.FromSeconds(2));
        reporter.Report("read", "read failed", UserNotificationKind.Error, throttle);
        Assert.Equal(2, notifier.Messages.Count);
    }

    [Fact]
    public void ResetAllowsImmediateReportForRecoveredKey()
    {
        var clock = new MutableClock();
        var notifier = new RecordingNotifier();
        var reporter = new NonFatalErrorReporter(notifier, new ImmediateDispatcher(), clock.Read);
        var throttle = TimeSpan.FromSeconds(30);

        reporter.Report("read", "first", UserNotificationKind.Error, throttle);
        reporter.Reset("read");
        reporter.Report("read", "second", UserNotificationKind.Error, throttle);

        Assert.Equal(2, notifier.Messages.Count);
    }
}
