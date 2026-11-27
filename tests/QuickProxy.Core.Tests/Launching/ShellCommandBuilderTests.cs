using QuickProxy.Core.Configuration;
using QuickProxy.Core.Contracts;
using QuickProxy.Core.Launching;

namespace QuickProxy.Core.Tests.Launching;

public sealed class ShellCommandBuilderTests
{
    private const string ExpectedUri = "http://127.0.0.1:7890";

    [Fact]
    public void ThreeShellCommandsUseHttpForHttps()
    {
        var endpoint = ProxyEndpoint.Parse(ExpectedUri);

        var powerShell = ShellCommandBuilder.Build(ShellKind.PowerShell, endpoint);
        var cmd = ShellCommandBuilder.Build(ShellKind.Cmd, endpoint);
        var gitBash = ShellCommandBuilder.Build(ShellKind.GitBash, endpoint);

        Assert.Contains($"$env:HTTP_PROXY='{ExpectedUri}'", powerShell, StringComparison.Ordinal);
        Assert.Contains($"$env:HTTPS_PROXY='{ExpectedUri}'", powerShell, StringComparison.Ordinal);
        Assert.Contains($"set \"HTTP_PROXY={ExpectedUri}\"", cmd, StringComparison.Ordinal);
        Assert.Contains($"set \"HTTPS_PROXY={ExpectedUri}\"", cmd, StringComparison.Ordinal);
        Assert.Contains($"HTTP_PROXY='{ExpectedUri}'", gitBash, StringComparison.Ordinal);
        Assert.Contains($"HTTPS_PROXY='{ExpectedUri}'", gitBash, StringComparison.Ordinal);
        Assert.Contains($"http_proxy='{ExpectedUri}'", gitBash, StringComparison.Ordinal);
        Assert.Contains($"https_proxy='{ExpectedUri}'", gitBash, StringComparison.Ordinal);
        Assert.DoesNotContain("https://", string.Concat(powerShell, cmd, gitBash), StringComparison.Ordinal);
    }

    [Fact]
    public void ThreeShellCommandsIncludeNoProxy()
    {
        var endpoint = ProxyEndpoint.Parse(ExpectedUri);
        var noProxy = "localhost,127.0.0.1,::1";

        var powerShell = ShellCommandBuilder.Build(ShellKind.PowerShell, endpoint, noProxy);
        var cmd = ShellCommandBuilder.Build(ShellKind.Cmd, endpoint, noProxy);
        var gitBash = ShellCommandBuilder.Build(ShellKind.GitBash, endpoint, noProxy);

        Assert.Contains($"$env:NO_PROXY='{noProxy}'", powerShell, StringComparison.Ordinal);
        Assert.Contains($"set \"NO_PROXY={noProxy}\"", cmd, StringComparison.Ordinal);
        Assert.Contains($"NO_PROXY='{noProxy}'", gitBash, StringComparison.Ordinal);
        Assert.Contains($"no_proxy='{noProxy}'", gitBash, StringComparison.Ordinal);
    }

    [Fact]
    public void DefaultNoProxyUsedWhenNotSpecified()
    {
        var endpoint = ProxyEndpoint.Parse(ExpectedUri);

        var powerShell = ShellCommandBuilder.Build(ShellKind.PowerShell, endpoint);
        var cmd = ShellCommandBuilder.Build(ShellKind.Cmd, endpoint);
        var gitBash = ShellCommandBuilder.Build(ShellKind.GitBash, endpoint);

        var defaultNoProxy = AppConfig.DefaultNoProxy;
        Assert.Contains($"$env:NO_PROXY='{defaultNoProxy}'", powerShell, StringComparison.Ordinal);
        Assert.Contains($"set \"NO_PROXY={defaultNoProxy}\"", cmd, StringComparison.Ordinal);
        Assert.Contains($"NO_PROXY='{defaultNoProxy}'", gitBash, StringComparison.Ordinal);
    }

    [Fact]
    public void SavedConfigIndependentOfSystemState()
    {
        var saved = ProxyEndpoint.Parse(ExpectedUri);
        var previousHttp = Environment.GetEnvironmentVariable("HTTP_PROXY");
        var previousHttps = Environment.GetEnvironmentVariable("HTTPS_PROXY");
        var previousNoProxy = Environment.GetEnvironmentVariable("NO_PROXY");
        try
        {
            Environment.SetEnvironmentVariable(
                "HTTP_PROXY",
                "http://127.0.0.1:1",
                EnvironmentVariableTarget.Process);
            Environment.SetEnvironmentVariable(
                "HTTPS_PROXY",
                "http://127.0.0.1:1",
                EnvironmentVariableTarget.Process);
            Environment.SetEnvironmentVariable(
                "NO_PROXY",
                "bad-proxy",
                EnvironmentVariableTarget.Process);

            foreach (var shell in Enum.GetValues<ShellKind>())
            {
                var command = ShellCommandBuilder.Build(shell, saved);

                Assert.Contains(ExpectedUri, command, StringComparison.Ordinal);
                Assert.DoesNotContain("127.0.0.1:1", command, StringComparison.Ordinal);
                Assert.Contains(AppConfig.DefaultNoProxy, command, StringComparison.Ordinal);
                Assert.DoesNotContain("bad-proxy", command, StringComparison.Ordinal);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("HTTP_PROXY", previousHttp, EnvironmentVariableTarget.Process);
            Environment.SetEnvironmentVariable("HTTPS_PROXY", previousHttps, EnvironmentVariableTarget.Process);
            Environment.SetEnvironmentVariable("NO_PROXY", previousNoProxy, EnvironmentVariableTarget.Process);
        }
    }
}
