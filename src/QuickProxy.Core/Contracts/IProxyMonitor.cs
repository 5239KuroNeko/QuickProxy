namespace QuickProxy.Core.Contracts;

/// <summary>
/// 系统代理变化通知。Start 幂等；Dispose 后停止新回调。回调允许来自后台线程。
/// </summary>
public interface IProxyMonitor : IDisposable
{
    event EventHandler? Changed;

    void Start();
}
