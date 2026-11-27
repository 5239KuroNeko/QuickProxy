namespace QuickProxy.App.Lifecycle;

/// <summary>
/// Current-user single-instance guard. Acquire and release must happen on the same
/// thread; activation is delivered through a cancellable listener.
/// </summary>
public interface ISingleInstanceGate : IDisposable
{
    bool TryAcquirePrimary();

    void SignalActivation();

    void StartActivationListener(Action onActivated, CancellationToken cancellationToken);
}
