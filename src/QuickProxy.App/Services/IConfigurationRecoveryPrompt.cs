using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Services;

public enum ConfigurationRecoveryChoice
{
    RestoreBackup,
    Reset,
    Exit,
}

/// <summary>
/// Asks the user explicitly how to recover a damaged configuration. There is no
/// default choice and implementations must never save defaults on their own.
/// </summary>
public interface IConfigurationRecoveryPrompt
{
    Task<ConfigurationRecoveryChoice> AskAsync(
        ConfigurationException failure,
        CancellationToken cancellationToken);
}
