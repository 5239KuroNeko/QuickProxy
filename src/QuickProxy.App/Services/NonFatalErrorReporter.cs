namespace QuickProxy.App.Services;

/// <summary>
/// Surfaces background warnings without allowing repeated failure ticks to spam
/// the user. Reports are marshalled through <see cref="IUiDispatcher.Post"/> and
/// never block a coordinator lock with a synchronous dispatcher call.
/// </summary>
public sealed class NonFatalErrorReporter
{
    private readonly IUserNotifier _notifier;
    private readonly IUiDispatcher _dispatcher;
    private readonly Func<DateTimeOffset> _clock;
    private readonly Dictionary<string, DateTimeOffset> _lastReported = new(StringComparer.Ordinal);
    private readonly HashSet<string> _reportedOnce = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    public NonFatalErrorReporter(
        IUserNotifier notifier,
        IUiDispatcher dispatcher,
        Func<DateTimeOffset>? clock = null)
    {
        ArgumentNullException.ThrowIfNull(notifier);
        ArgumentNullException.ThrowIfNull(dispatcher);

        _notifier = notifier;
        _dispatcher = dispatcher;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public void Report(
        string key,
        string message,
        UserNotificationKind kind,
        TimeSpan throttle)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(message);
        ArgumentOutOfRangeException.ThrowIfLessThan(throttle, TimeSpan.Zero);

        _dispatcher.Post(() =>
        {
            lock (_gate)
            {
                var now = _clock();
                if (_lastReported.TryGetValue(key, out var last) && now - last < throttle)
                {
                    return;
                }

                _lastReported[key] = now;
            }

            Notify(kind, message);
        });
    }

    public void ReportOnce(string key, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(message);

        _dispatcher.Post(() =>
        {
            lock (_gate)
            {
                if (!_reportedOnce.Add(key))
                {
                    return;
                }
            }

            Notify(UserNotificationKind.Warning, message);
        });
    }

    /// <summary>Clears suppression after the condition recovers.</summary>
    public void Reset(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        lock (_gate)
        {
            _lastReported.Remove(key);
            _reportedOnce.Remove(key);
        }
    }

    private void Notify(UserNotificationKind kind, string message)
    {
        switch (kind)
        {
            case UserNotificationKind.Info:
                _notifier.ShowInfo(message);
                break;
            case UserNotificationKind.Warning:
                _notifier.ShowWarning(message);
                break;
            case UserNotificationKind.Error:
                _notifier.ShowError(message);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown notification kind.");
        }
    }
}
