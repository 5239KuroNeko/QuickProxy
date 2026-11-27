using QuickProxy.Core.Contracts;

namespace QuickProxy.Windows.Launching;

/// <summary>
/// Launches applications without a shell and starts the proxy CMD window through
/// a native creation path that guarantees a new interactive console.
/// </summary>
public sealed class WindowsProcessLauncher : IProcessLauncher
{
    private const string CmdFileName = "cmd.exe";

    private readonly IProcessStarter _starter;

    public WindowsProcessLauncher()
        : this(new WindowsProcessStarter())
    {
    }

    internal WindowsProcessLauncher(IProcessStarter starter)
    {
        ArgumentNullException.ThrowIfNull(starter);
        _starter = starter;
    }

    public void Start(LaunchSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        var mode = IsCmdExecutable(spec.FileName)
            ? ProcessLaunchMode.InteractiveConsole
            : ProcessLaunchMode.Application;
        _starter.Start(spec, mode);
    }

    private static bool IsCmdExecutable(string fileName) =>
        string.Equals(Path.GetFileName(fileName), CmdFileName, StringComparison.OrdinalIgnoreCase);
}
