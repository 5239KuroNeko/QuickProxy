namespace QuickProxy.Core.Contracts;

/// <summary>分类配置故障，供 UI 决定提示与恢复入口。</summary>
public enum ConfigurationErrorKind
{
    Corrupt,
    UnsupportedVersion,
    Unreadable,
    Unwritable,
    BackupUnavailable,
}
