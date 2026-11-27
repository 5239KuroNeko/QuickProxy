namespace QuickProxy.Core.Contracts;

/// <summary>
/// A configured application that can be launched with the saved proxy environment.
/// </summary>
public sealed record AppEntry
{
    public AppEntry(
        Guid id,
        string name,
        string executablePath,
        string? arguments,
        string? workingDirectory,
        bool injectProxyServer = false)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(executablePath);

        Id = id;
        Name = name;
        ExecutablePath = executablePath;
        Arguments = arguments ?? string.Empty;
        WorkingDirectory = string.IsNullOrWhiteSpace(workingDirectory) ? null : workingDirectory;
        InjectProxyServer = injectProxyServer;
    }

    public Guid Id { get; }

    public string Name { get; }

    public string ExecutablePath { get; }

    /// <summary>Windows raw argument string; never passed through a shell.</summary>
    public string Arguments { get; }

    /// <summary>Null means "use the program directory".</summary>
    public string? WorkingDirectory { get; }

    /// <summary>
    /// When true, launch appends <c>--proxy-server=host:port</c> from the current
    /// proxy endpoint without rewriting <see cref="Arguments"/>.
    /// </summary>
    public bool InjectProxyServer { get; }
}
