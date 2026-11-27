using QuickProxy.Core.Contracts;

namespace QuickProxy.Windows.Proxy;

/// <summary>
/// Watches system proxy changes through registry notifications, with a five second
/// fallback read trigger that covers missed notifications. Start is idempotent;
/// a native notification failure leaves the fallback poll running, reports the
/// degraded channel once and allows a later Start to retry the native channel.
/// Dispose stops new callbacks and releases the notifier and timer.
/// </summary>
public sealed class WindowsProxyMonitor : IProxyMonitor
{
    private readonly IProxyChangeNotifier _notifier;
    private readonly TimeSpan _fallbackInterval;
    private readonly Func<TimeSpan, Action, IDisposable> _timerFactory;
    private readonly object _sync = new();

    private IDisposable? _timer;
    private bool _started;
    private bool _attached;
    private bool _nativeStarted;
    private bool _disposed;

    public WindowsProxyMonitor()
        : this(new RegistryProxyChangeNotifier(), DefaultFallbackInterval, CreateFallbackTimer)
    {
    }

    internal WindowsProxyMonitor(
        IProxyChangeNotifier notifier,
        TimeSpan fallbackInterval,
        Func<TimeSpan, Action, IDisposable> timerFactory)
    {
        ArgumentNullException.ThrowIfNull(notifier);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(fallbackInterval, TimeSpan.Zero);
        ArgumentNullException.ThrowIfNull(timerFactory);

        _notifier = notifier;
        _fallbackInterval = fallbackInterval;
        _timerFactory = timerFactory;
    }

    public event EventHandler? Changed;

    /// <summary>
    /// Raised when the low-latency registry notification channel is degraded and
    /// only the fallback poll is active. The monitor continues to work and retries
    /// the native channel; the UI should surface a non-fatal warning.
    /// </summary>
    public event Action<Exception>? MonitoringFailed;

    internal static TimeSpan DefaultFallbackInterval => TimeSpan.FromSeconds(5);

    public void Start()
    {
        Exception? timerFailure = null;
        Exception? nativeFailure = null;
        lock (_sync)
        {
            if (_disposed || (_started && _nativeStarted))
            {
                return;
            }

            if (!_attached)
            {
                _notifier.Changed += OnNotifierChanged;
                _notifier.Failed += OnNotifierFailed;
                _attached = true;
            }

            if (_timer is null)
            {
                try
                {
                    _timer = _timerFactory(_fallbackInterval, OnFallbackTick);
                }
                catch (Exception exception)
                {
                    // The timer is the guaranteed path; unwind the subscription so
                    // a later Start can retry cleanly instead of observing a
                    // half-started monitor.
                    _notifier.Changed -= OnNotifierChanged;
                    _notifier.Failed -= OnNotifierFailed;
                    _attached = false;
                    _started = false;
                    _timer = null;
                    timerFailure = exception;
                }
            }

            if (timerFailure is null)
            {
                _started = true;
                if (!_nativeStarted)
                {
                    try
                    {
                        _notifier.Start();
                        _nativeStarted = true;
                    }
                    catch (Exception exception)
                    {
                        // Fallback polling is already active. Surface the degraded
                        // native channel and keep _nativeStarted false so a later
                        // Start can retry it without duplicating subscriptions.
                        nativeFailure = exception;
                    }
                }
            }
        }

        if (timerFailure is not null)
        {
            throw new InvalidOperationException(
                "Could not start the system proxy fallback timer.",
                timerFailure);
        }

        if (nativeFailure is not null)
        {
            RaiseMonitoringFailed(nativeFailure);
        }
    }

    public void Dispose()
    {
        IDisposable? timer;
        bool attached;
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _started = false;
            timer = _timer;
            _timer = null;
            attached = _attached;
            _attached = false;
        }

        timer?.Dispose();
        if (attached)
        {
            _notifier.Changed -= OnNotifierChanged;
            _notifier.Failed -= OnNotifierFailed;
        }

        _notifier.Dispose();
    }

    private void OnNotifierChanged(object? sender, EventArgs e) => RaiseChanged();

    private void OnFallbackTick() => RaiseChanged();

    private void OnNotifierFailed(Exception exception)
    {
        lock (_sync)
        {
            if (_disposed || !_started)
            {
                return;
            }
        }

        RaiseMonitoringFailed(exception);
    }

    private void RaiseChanged()
    {
        try
        {
            lock (_sync)
            {
                if (_disposed || !_started)
                {
                    return;
                }

                // Raised inside the lock so Dispose cannot return while a callback
                // is still being delivered.
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (Exception)
        {
            // A subscriber failure must not escape a registry or timer callback.
        }
    }

    private void RaiseMonitoringFailed(Exception exception)
    {
        try
        {
            MonitoringFailed?.Invoke(exception);
        }
        catch (Exception)
        {
            // A subscriber failure must not escape a notifier callback.
        }
    }

    private static IDisposable CreateFallbackTimer(TimeSpan interval, Action callback) =>
        new Timer(_ => callback(), null, interval, interval);
}
