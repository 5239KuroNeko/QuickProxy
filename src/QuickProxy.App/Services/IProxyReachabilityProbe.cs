using QuickProxy.Core.Configuration;

namespace QuickProxy.App.Services;

/// <summary>
/// Checks whether the saved HTTP proxy endpoint accepts a TCP connection.
/// </summary>
public interface IProxyReachabilityProbe
{
    /// <summary>
    /// Returns <see langword="true"/> when a TCP connect to the endpoint's host
    /// and port succeeds within the implementation's timeout.
    /// </summary>
    Task<bool> CanConnectAsync(ProxyEndpoint endpoint, CancellationToken cancellationToken);
}
