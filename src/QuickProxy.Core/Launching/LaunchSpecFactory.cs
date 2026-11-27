using QuickProxy.Core.Configuration;
using QuickProxy.Core.Contracts;

namespace QuickProxy.Core.Launching;

/// <summary>
/// Resolves configured applications and the proxy CMD window into validated
/// launch specifications. Arguments are kept as the user's raw Windows argument
/// string and are never routed through a shell.
/// </summary>
public static class LaunchSpecFactory
{
    private const string CmdExecutableName = "cmd.exe";
    private const string CmdArguments = "/d /k";

    public static LaunchSpec ForApplication(AppEntry entry, ProxyEndpoint endpoint, string? noProxy = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(endpoint);

        if (string.IsNullOrWhiteSpace(entry.ExecutablePath))
        {
            throw new ArgumentException("Executable path must not be empty.", nameof(entry));
        }

        // Resolve once: both validation and the launch spec must use the same
        // absolute path, so a later working-directory change cannot reinterpret it.
        var fileName = Path.GetFullPath(entry.ExecutablePath);
        if (!string.Equals(Path.GetExtension(fileName), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Only .exe applications can be launched.", nameof(entry));
        }

        if (!File.Exists(fileName))
        {
            throw new FileNotFoundException($"Executable was not found: {fileName}", fileName);
        }

        var workingDirectory = entry.WorkingDirectory
            ?? Path.GetDirectoryName(fileName)!;
        if (!Directory.Exists(workingDirectory))
        {
            throw new DirectoryNotFoundException($"Working directory was not found: {workingDirectory}");
        }

        return new LaunchSpec(
            fileName,
            BuildArguments(entry, endpoint),
            workingDirectory,
            ProxyEnvironment(endpoint, noProxy));
    }

    private static string BuildArguments(AppEntry entry, ProxyEndpoint endpoint)
    {
        if (!entry.InjectProxyServer)
        {
            return entry.Arguments;
        }

        var flag = "--proxy-server=" + endpoint.ServerAddress;
        return string.IsNullOrWhiteSpace(entry.Arguments)
            ? flag
            : entry.Arguments + " " + flag;
    }

    public static LaunchSpec ForCmd(ProxyEndpoint endpoint, string? noProxy = null)
    {
        ArgumentNullException.ThrowIfNull(endpoint);

        var fileName = Path.Combine(Environment.SystemDirectory, CmdExecutableName);
        if (!File.Exists(fileName))
        {
            throw new FileNotFoundException("cmd.exe was not found in the system directory.", fileName);
        }

        return new LaunchSpec(fileName, CmdArguments, AppContext.BaseDirectory, ProxyEnvironment(endpoint, noProxy));
    }

    private static Dictionary<string, string> ProxyEnvironment(ProxyEndpoint endpoint, string? noProxy)
    {
        var noProxyValue = string.IsNullOrWhiteSpace(noProxy) ? AppConfig.DefaultNoProxy : noProxy.Trim();
        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["HTTP_PROXY"] = endpoint.HttpUri,
            ["HTTPS_PROXY"] = endpoint.HttpUri,
            ["NO_PROXY"] = noProxyValue,
        };
    }
}
