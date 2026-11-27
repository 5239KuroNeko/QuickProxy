namespace QuickProxy.Core.Contracts;

public interface IProxyPrompter
{
    Task<ProxyChoice> ConfirmAsync(ProxyPrompt prompt, CancellationToken cancellationToken);
}
