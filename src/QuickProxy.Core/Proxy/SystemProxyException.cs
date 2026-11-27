namespace QuickProxy.Core.Proxy;

/// <summary>
/// System proxy read, write, or WinINet refresh failure. The inner exception keeps
/// the platform error for diagnostics; the message is suitable for the UI.
/// </summary>
public sealed class SystemProxyException : Exception
{
    public SystemProxyException(string message)
        : base(message)
    {
    }

    public SystemProxyException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
