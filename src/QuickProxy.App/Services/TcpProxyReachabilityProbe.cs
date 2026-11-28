using System.IO;
using System.Net.Sockets;
using QuickProxy.Core.Configuration;

namespace QuickProxy.App.Services;

/// <summary>
/// TCP connect probe for the saved proxy host:port. No HTTP request is issued.
/// </summary>
public sealed class TcpProxyReachabilityProbe : IProxyReachabilityProbe
{
    public const int DefaultTimeoutMilliseconds = 2500;

    private readonly Func<string, int, CancellationToken, Task<bool>> _connectAsync;
    private readonly int _timeoutMilliseconds;

    public TcpProxyReachabilityProbe(int timeoutMilliseconds = DefaultTimeoutMilliseconds)
        : this(ConnectWithTimeoutAsync, timeoutMilliseconds)
    {
    }

    /// <summary>Test seam: inject a deterministic connect result.</summary>
    public TcpProxyReachabilityProbe(
        Func<string, int, CancellationToken, Task<bool>> connectAsync,
        int timeoutMilliseconds = DefaultTimeoutMilliseconds)
    {
        ArgumentNullException.ThrowIfNull(connectAsync);
        _connectAsync = connectAsync;
        _timeoutMilliseconds = timeoutMilliseconds > 0
            ? timeoutMilliseconds
            : DefaultTimeoutMilliseconds;
    }

    public async Task<bool> CanConnectAsync(ProxyEndpoint endpoint, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(endpoint);

        var uri = new Uri(endpoint.HttpUri);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_timeoutMilliseconds);

        try
        {
            return await _connectAsync(uri.IdnHost, uri.Port, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
        catch (SocketException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static async Task<bool> ConnectWithTimeoutAsync(
        string host,
        int port,
        CancellationToken cancellationToken)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
        return client.Connected;
    }
}
