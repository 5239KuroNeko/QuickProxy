namespace QuickProxy.App.Services;

/// <summary>
/// Retries an idempotent monitor start after a degraded notification. A failure
/// raised during an attempt schedules the next attempt; a successful retry stops
/// the loop. This avoids duplicate monitor subscriptions and never runs inside a
/// coordinator lock.
/// </summary>
public sealed class MonitorRetryScheduler : IDisposable
{
    private static readonly TimeSpan DefaultDelay = TimeSpan.FromSeconds(30);

    private readonly Action _retryAction;
    private readonly Func<CancellationToken, Task> _delay;
    private readonly object _gate = new();
    private readonly CancellationTokenSource _lifetime = new();

    private bool _scheduled;
    private bool _pending;
    private bool _disposed;

    public MonitorRetryScheduler(
        Action retryAction,
        Func<CancellationToken, Task>? delay = null)
    {
        ArgumentNullException.ThrowIfNull(retryAction);

        _retryAction = retryAction;
        _delay = delay ?? (token => Task.Delay(DefaultDelay, token));
    }

    public void RequestRetry()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            if (_scheduled)
            {
                _pending = true;
                return;
            }

            _scheduled = true;
        }

        _ = RunAttemptAsync();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        try
        {
            _lifetime.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already disposed.
        }

        _lifetime.Dispose();
    }

    private async Task RunAttemptAsync()
    {
        var reschedule = false;
        try
        {
            await _delay(_lifetime.Token).ConfigureAwait(false);
            if (_disposed)
            {
                return;
            }

            try
            {
                _retryAction();
            }
            catch (Exception)
            {
                // The monitor reports its own failures; a throw here is non-fatal.
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            lock (_gate)
            {
                _scheduled = false;
                reschedule = _pending && !_disposed;
                _pending = false;
            }
        }

        if (reschedule)
        {
            RequestRetry();
        }
    }
}
