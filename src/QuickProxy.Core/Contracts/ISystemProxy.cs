namespace QuickProxy.Core.Contracts;

public interface ISystemProxy
{
    Task<ProxySnapshot> ReadAsync(CancellationToken cancellationToken);

    Task SetEnabledAsync(bool enabled, CancellationToken cancellationToken);

    Task SetServerAsync(string server, CancellationToken cancellationToken);

    /// <summary>
    /// 一次逻辑更新中写入需要的字段；null 保留对应字段。写入后通知并读回验证。
    /// </summary>
    Task SetStateAsync(bool? enabled, string? server, CancellationToken cancellationToken);
}
