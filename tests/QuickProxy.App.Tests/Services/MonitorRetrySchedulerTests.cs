using QuickProxy.App.Services;

namespace QuickProxy.App.Tests.Services;

public sealed class MonitorRetrySchedulerTests
{
    [Fact]
    public async Task FailureDuringAttemptSchedulesAnotherRetryThenSuccessStops()
    {
        var attempts = 0;
        var secondAttempt = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        MonitorRetryScheduler? scheduler = null;
        scheduler = new MonitorRetryScheduler(
            () =>
            {
                var attempt = Interlocked.Increment(ref attempts);
                if (attempt == 1)
                {
                    // Simulate MonitoringFailed being raised synchronously by Start().
                    scheduler!.RequestRetry();
                }
                else if (attempt == 2)
                {
                    secondAttempt.TrySetResult();
                }
            },
            _ => Task.CompletedTask);

        using (scheduler)
        {
            scheduler.RequestRetry();
            await secondAttempt.Task.WaitAsync(TimeSpan.FromSeconds(2));
            await Task.Delay(TimeSpan.FromMilliseconds(100));
        }

        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task DisposeStopsPendingRetry()
    {
        var attempts = 0;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var scheduler = new MonitorRetryScheduler(
            () => Interlocked.Increment(ref attempts),
            _ => release.Task);

        scheduler.RequestRetry();
        scheduler.Dispose();
        release.TrySetResult();
        await Task.Delay(TimeSpan.FromMilliseconds(100));

        Assert.Equal(0, attempts);
    }
}
