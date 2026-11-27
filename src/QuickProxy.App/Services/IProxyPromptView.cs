using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Services;

/// <summary>
/// Minimal window surface used by the prompt coordinator so cancellation and
/// user choices can be tested without a WPF message loop.
/// </summary>
public interface IProxyPromptView
{
    event EventHandler? Closed;

    event Action<ProxyChoice>? ChoiceSelected;

    void ShowPrompt(ProxyPrompt prompt);

    void ClosePrompt();
}
