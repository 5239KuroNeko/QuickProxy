using QuickProxy.Core.Configuration;
using QuickProxy.Core.Contracts;
using QuickProxy.Core.Proxy;

namespace QuickProxy.App.Services;

/// <summary>
/// Forwards the sealed coordinator's callbacks without touching the contracts.
/// The controller's handler only posts to the UI dispatcher.
/// </summary>
public sealed class ProxyControl : IProxyControl
{
    private readonly ProxyCoordinator _coordinator;
    private bool _disposed;

    public ProxyControl(ProxyCoordinator coordinator)
    {
        ArgumentNullException.ThrowIfNull(coordinator);
        _coordinator = coordinator;
        _coordinator.SnapshotChanged += OnSnapshotChanged;
        _coordinator.ReadFailed += OnReadFailed;
        _coordinator.OperationFailed += OnOperationFailed;
    }

    public event Action<ProxySnapshot>? SnapshotChanged;

    public event Action<Exception>? ReadFailed;

    public event Action<Exception>? OperationFailed;

    public Exception? LastExitFailure => _coordinator.LastExitFailure;

    public Task RefreshAsync(ProxyEndpoint endpoint, CancellationToken cancellationToken) =>
        _coordinator.RefreshAsync(endpoint, cancellationToken);

    public Task ToggleAsync(ProxyEndpoint endpoint, CancellationToken cancellationToken) =>
        _coordinator.ToggleAsync(endpoint, cancellationToken);

    public Task<bool> TryExitAsync(CancellationToken cancellationToken) =>
        _coordinator.TryExitAsync(cancellationToken);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _coordinator.SnapshotChanged -= OnSnapshotChanged;
        _coordinator.ReadFailed -= OnReadFailed;
        _coordinator.OperationFailed -= OnOperationFailed;
        _coordinator.Dispose();
    }

    private void OnSnapshotChanged(ProxySnapshot snapshot) => SnapshotChanged?.Invoke(snapshot);

    private void OnReadFailed(Exception exception) => ReadFailed?.Invoke(exception);

    private void OnOperationFailed(Exception exception) => OperationFailed?.Invoke(exception);
}
