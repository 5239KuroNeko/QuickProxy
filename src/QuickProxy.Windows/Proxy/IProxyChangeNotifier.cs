namespace QuickProxy.Windows.Proxy;

/// <summary>
/// Push notification source for current-user Internet Settings changes. The event
/// may be raised on a background thread. Dispose must release the underlying
/// registry wait handles and stop new events.
/// </summary>
internal interface IProxyChangeNotifier : IDisposable
{
    event EventHandler? Changed;

    /// <summary>
    /// Raised once per failure episode when the native notification channel cannot
    /// be used. Implementations retry in the background; the monitor keeps polling.
    /// </summary>
    event Action<Exception>? Failed;

    void Start();
}
