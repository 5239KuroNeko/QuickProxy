namespace QuickProxy.Core.Contracts;

/// <summary>
/// Observed system proxy state. <see cref="Server"/> keeps the original registry
/// string; a missing registry value is represented by the empty string.
/// </summary>
public sealed record ProxySnapshot(bool Enabled, string Server, bool HasAutoConfiguration);
