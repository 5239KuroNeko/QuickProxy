using QuickProxy.Core.Contracts;
using QuickProxy.Windows.Launching;

namespace QuickProxy.Windows.Tests.Launching;

internal sealed class RecordingProcessStarter : IProcessStarter
{
    public List<ProcessStartRequest> Requests { get; } = [];

    public void Start(LaunchSpec spec, ProcessLaunchMode mode)
    {
        Requests.Add(new ProcessStartRequest(spec, mode));
    }
}

internal sealed record ProcessStartRequest(LaunchSpec Spec, ProcessLaunchMode Mode);
