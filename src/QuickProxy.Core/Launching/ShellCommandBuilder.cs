using QuickProxy.Core.Configuration;
using QuickProxy.Core.Contracts;

namespace QuickProxy.Core.Launching;

/// <summary>
/// Builds copy-paste shell commands for the saved proxy endpoint. The command
/// text is never executed by QuickProxy and never interpolates untrusted text:
/// <see cref="ProxyEndpoint.HttpUri"/> is a validated HTTP URI containing only
/// scheme, host and port characters.
/// </summary>
public static class ShellCommandBuilder
{
    public static string Build(ShellKind kind, ProxyEndpoint endpoint, string? noProxy = null)
    {
        ArgumentNullException.ThrowIfNull(endpoint);

        var uri = endpoint.HttpUri;
        var noProxyValue = string.IsNullOrWhiteSpace(noProxy) ? AppConfig.DefaultNoProxy : noProxy.Trim();

        return kind switch
        {
            ShellKind.PowerShell =>
                $"$env:HTTP_PROXY='{uri}'; $env:HTTPS_PROXY='{uri}'; $env:NO_PROXY='{noProxyValue}'",
            ShellKind.Cmd =>
                $"set \"HTTP_PROXY={uri}\" && set \"HTTPS_PROXY={uri}\" && set \"NO_PROXY={noProxyValue}\"",
            ShellKind.GitBash =>
                $"export HTTP_PROXY='{uri}' HTTPS_PROXY='{uri}' http_proxy='{uri}' https_proxy='{uri}' NO_PROXY='{noProxyValue}' no_proxy='{noProxyValue}'",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unsupported shell kind."),
        };
    }
}
