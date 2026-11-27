namespace QuickProxy.Core.Contracts;

/// <summary>配置读取、写入、恢复或重置失败，带可供 UI 分类的 <see cref="Kind"/>。</summary>
public sealed class ConfigurationException : Exception
{
    public ConfigurationException(ConfigurationErrorKind kind, string message)
        : base(message)
    {
        Kind = kind;
    }

    public ConfigurationException(ConfigurationErrorKind kind, string message, Exception innerException)
        : base(message, innerException)
    {
        Kind = kind;
    }

    public ConfigurationErrorKind Kind { get; }
}
