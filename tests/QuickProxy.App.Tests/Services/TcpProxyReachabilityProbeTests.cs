using QuickProxy.App.Services;
using QuickProxy.Core.Configuration;

namespace QuickProxy.App.Tests.Services;

/// <summary>
/// Proxy reachability is a TCP connect to the saved host:port — no HTTP hop.
/// </summary>
public sealed class TcpProxyReachabilityProbeTests
{
    [Fact]
    public async Task ReportsReachableWhenConnectSucceeds()
    {
        var probe = new TcpProxyReachabilityProbe(
            (_, _, _) => Task.FromResult(true));

        var ok = await probe.CanConnectAsync(
            ProxyEndpoint.Parse("127.0.0.1:7890"),
            CancellationToken.None);

        Assert.True(ok);
    }

    [Fact]
    public async Task ReportsUnreachableWhenConnectFails()
    {
        var probe = new TcpProxyReachabilityProbe(
            (_, _, _) => Task.FromResult(false));

        var ok = await probe.CanConnectAsync(
            ProxyEndpoint.Parse("127.0.0.1:7890"),
            CancellationToken.None);

        Assert.False(ok);
    }

    [Fact]
    public async Task PassesHostAndPortFromEndpoint()
    {
        string? host = null;
        int port = 0;
        var probe = new TcpProxyReachabilityProbe((h, p, _) =>
        {
            host = h;
            port = p;
            return Task.FromResult(true);
        });

        await probe.CanConnectAsync(
            ProxyEndpoint.Parse("http://proxy.example:10808"),
            CancellationToken.None);

        Assert.Equal("proxy.example", host);
        Assert.Equal(10808, port);
    }
}
