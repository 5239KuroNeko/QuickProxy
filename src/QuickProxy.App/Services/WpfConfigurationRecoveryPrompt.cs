using QuickProxy.App.Views;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Services;

/// <summary>
/// Shows the explicit recovery dialog. A window close is treated as "cancel and
/// exit"; token cancellation closes the window before the task is cancelled.
/// </summary>
public sealed class WpfConfigurationRecoveryPrompt : IConfigurationRecoveryPrompt
{
    private readonly IUiDispatcher _dispatcher;
    private readonly Func<ConfigurationRecoveryWindow> _windowFactory;

    public WpfConfigurationRecoveryPrompt(IUiDispatcher dispatcher)
        : this(dispatcher, static () => new ConfigurationRecoveryWindow())
    {
    }

    public WpfConfigurationRecoveryPrompt(
        IUiDispatcher dispatcher,
        Func<ConfigurationRecoveryWindow> windowFactory)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(windowFactory);

        _dispatcher = dispatcher;
        _windowFactory = windowFactory;
    }

    public async Task<ConfigurationRecoveryChoice> AskAsync(
        ConfigurationException failure,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(failure);
        cancellationToken.ThrowIfCancellationRequested();

        var completion = new TaskCompletionSource<ConfigurationRecoveryChoice>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        ConfigurationRecoveryWindow? window = null;
        var resolved = 0;
        var cancellationRequested = 0;
        ConfigurationRecoveryChoice? pendingChoice = null;

        void Resolve(ConfigurationRecoveryChoice choice)
        {
            if (Interlocked.Exchange(ref resolved, 1) == 0)
            {
                completion.TrySetResult(choice);
            }
        }

        await _dispatcher.InvokeAsync(() =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                completion.TrySetCanceled(cancellationToken);
                return;
            }

            window = _windowFactory();
            window.ChoiceSelected += choice =>
            {
                pendingChoice = choice;
                window.Close();
            };
            window.Closed += (_, _) =>
            {
                if (Volatile.Read(ref cancellationRequested) != 0)
                {
                    if (Interlocked.Exchange(ref resolved, 1) == 0)
                    {
                        completion.TrySetCanceled(cancellationToken);
                    }
                }
                else
                {
                    Resolve(pendingChoice ?? ConfigurationRecoveryChoice.Exit);
                }
            };
            window.ShowPrompt(failure);
        }).ConfigureAwait(false);

        using var registration = cancellationToken.Register(() =>
        {
            Volatile.Write(ref cancellationRequested, 1);
            _dispatcher.Post(() => window?.Close());
        });

        if (cancellationToken.IsCancellationRequested)
        {
            Volatile.Write(ref cancellationRequested, 1);
            _dispatcher.Post(() => window?.Close());
        }

        return await completion.Task.ConfigureAwait(false);
    }
}
