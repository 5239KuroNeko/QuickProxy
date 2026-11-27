using QuickProxy.App.Properties;
using QuickProxy.App.Services;

namespace QuickProxy.App.Views;

/// <summary>
/// The real confirmation surface: shows a modal <see cref="ConfirmWindow"/>
/// owned by the requesting window. Tests substitute
/// <see cref="IConfirmationService"/> instead of driving real dialogs.
/// </summary>
public sealed class ConfirmWindowService : IConfirmationService
{
    private readonly Func<System.Windows.Window?>? _ownerProvider;

    public ConfirmWindowService(Func<System.Windows.Window?>? ownerProvider = null) =>
        _ownerProvider = ownerProvider;

    public ConfirmationOutcome Confirm(
        string heading,
        string body,
        string primaryText,
        string secondaryText)
    {
        var owner = _ownerProvider?.Invoke();
        var window = new ConfirmWindow();

        if (owner is { IsVisible: true })
        {
            window.Owner = owner;
            window.WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner;
        }
        else
        {
            window.WindowStartupLocation = System.Windows.WindowStartupLocation.CenterScreen;
        }

        window.Configure(
            heading,
            body,
            primaryText,
            secondaryText,
            QuickProxy.App.Properties.Resources.PromptCancelButton);

        return window.ShowDialog() switch
        {
            true => Blocker(window),
            _ => ConfirmationOutcome.Cancel,
        };

        static ConfirmationOutcome Blocker(ConfirmWindow window) =>
            window.Outcome == ConfirmOutcome.Primary
                ? ConfirmationOutcome.Primary
                : ConfirmationOutcome.Secondary;
    }
}