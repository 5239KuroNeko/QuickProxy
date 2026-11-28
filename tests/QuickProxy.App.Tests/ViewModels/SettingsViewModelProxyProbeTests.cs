using QuickProxy.App.Properties;
using QuickProxy.App.Services;
using QuickProxy.App.Tests.Fakes;
using QuickProxy.App.ViewModels;
using QuickProxy.Core.Configuration;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Tests.ViewModels;

public sealed class SettingsViewModelProxyProbeTests
{
    [Fact]
    public async Task ProbeRejectsInvalidAddressWithoutCallingNetwork()
    {
        var probe = new RecordingProbe();
        var vm = Create(probe);
        vm.ProxyAddress = "not-a-proxy";

        await vm.ProbeProxyAsync();

        Assert.Equal(0, probe.Calls);
        Assert.Equal(Resources.ProxyProbeNeedValidAddress, vm.ProxyProbeMessage);
        Assert.False(vm.IsProxyProbeSuccess);
        Assert.False(vm.IsProxyProbing);
    }

    [Fact]
    public async Task ProbeReportsReachableWhenTcpSucceeds()
    {
        var probe = new RecordingProbe { Result = true };
        var vm = Create(probe);
        vm.ProxyAddress = "http://127.0.0.1:7890";

        await vm.ProbeProxyAsync();

        Assert.Equal(1, probe.Calls);
        Assert.Equal("127.0.0.1", probe.LastHost);
        Assert.Equal(7890, probe.LastPort);
        Assert.Equal(Resources.ProxyProbeReachable, vm.ProxyProbeMessage);
        Assert.True(vm.IsProxyProbeSuccess);
        Assert.False(vm.IsProxyProbing);
    }

    [Fact]
    public async Task ProbeReportsUnreachableWhenTcpFails()
    {
        var probe = new RecordingProbe { Result = false };
        var vm = Create(probe);
        vm.ProxyAddress = "10.39.0.9:10808";

        await vm.ProbeProxyAsync();

        Assert.Equal(Resources.ProxyProbeUnreachable, vm.ProxyProbeMessage);
        Assert.False(vm.IsProxyProbeSuccess);
    }

    private static SettingsViewModel Create(IProxyReachabilityProbe probe)
    {
        return new SettingsViewModel(
            AppConfig.Default,
            new RecordingConfigStore(),
            (_, _) => Task.CompletedTask,
            new RecordingNotifier(),
            reachabilityProbe: probe);
    }

    private sealed class RecordingProbe : IProxyReachabilityProbe
    {
        public bool Result { get; set; }

        public int Calls { get; private set; }

        public string? LastHost { get; private set; }

        public int LastPort { get; private set; }

        public Task<bool> CanConnectAsync(ProxyEndpoint endpoint, CancellationToken cancellationToken)
        {
            Calls++;
            var uri = new Uri(endpoint.HttpUri);
            LastHost = uri.IdnHost;
            LastPort = uri.Port;
            return Task.FromResult(Result);
        }
    }
}
