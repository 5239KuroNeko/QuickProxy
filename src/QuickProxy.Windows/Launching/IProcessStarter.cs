using QuickProxy.Core.Contracts;

namespace QuickProxy.Windows.Launching;

internal enum ProcessLaunchMode
{
    Application,
    InteractiveConsole,
}

internal interface IProcessStarter
{
    void Start(LaunchSpec spec, ProcessLaunchMode mode);
}
