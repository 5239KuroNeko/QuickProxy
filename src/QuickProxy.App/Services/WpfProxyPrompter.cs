using QuickProxy.App.Views;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Services;

/// <summary>WPF implementation of the coordinator's prompt abstraction.</summary>
public sealed class WpfProxyPrompter : IProxyPrompter, IDisposable
{
    private readonly ProxyPromptCoordinator _coordinator;

    public WpfProxyPrompter(IUiDispatcher dispatcher)
        : this(dispatcher, static () => new ProxyPromptWindow())
    {
    }

    public WpfProxyPrompter(IUiDispatcher dispatcher, Func<IProxyPromptView> viewFactory)
    {
        _coordinator = new ProxyPromptCoordinator(dispatcher, viewFactory);
    }

    public Task<ProxyChoice> ConfirmAsync(ProxyPrompt prompt, CancellationToken cancellationToken) =>
        _coordinator.ConfirmAsync(prompt, cancellationToken);

    public void Dispose() => _coordinator.Dispose();
}
