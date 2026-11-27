namespace QuickProxy.App.Services;

/// <summary>
/// Marshals work onto the WPF dispatcher without blocking. Production
/// implementations must use BeginInvoke/InvokeAsync and never synchronous Invoke.
/// </summary>
public interface IUiDispatcher
{
    void Post(Action action);

    Task InvokeAsync(Action action);
}
