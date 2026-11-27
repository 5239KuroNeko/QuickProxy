using QuickProxy.Core.Configuration;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Services;

/// <summary>
/// Testable façade over <see cref="QuickProxy.Core.Proxy.ProxyCoordinator"/>; the
/// coordinator itself is sealed and must not be constructed by UI tests.
/// </summary>
public interface IProxyControl : IDisposable
{
    event Action<ProxySnapshot>? SnapshotChanged;

    event Action<Exception>? ReadFailed;

    event Action<Exception>? OperationFailed;

    Exception? LastExitFailure { get; }

    Task RefreshAsync(ProxyEndpoint endpoint, CancellationToken cancellationToken);

    Task ToggleAsync(ProxyEndpoint endpoint, CancellationToken cancellationToken);

    Task<bool> TryExitAsync(CancellationToken cancellationToken);
}
