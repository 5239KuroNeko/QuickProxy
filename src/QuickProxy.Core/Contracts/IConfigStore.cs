namespace QuickProxy.Core.Contracts;

public interface IConfigStore
{
    Task<AppConfig> LoadAsync(CancellationToken cancellationToken);

    Task SaveAsync(AppConfig config, CancellationToken cancellationToken);

    /// <summary>显式恢复最近一次有效备份；恢复前校验备份并保留当前原件。</summary>
    Task<AppConfig> RestoreBackupAsync(CancellationToken cancellationToken);

    /// <summary>显式重置为默认配置；重置前保留当前原件。</summary>
    Task<AppConfig> ResetAsync(CancellationToken cancellationToken);
}
