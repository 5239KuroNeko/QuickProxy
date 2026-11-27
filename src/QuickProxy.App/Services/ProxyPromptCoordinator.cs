using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Services;

/// <summary>
/// Serializes prompt windows and owns their async completion. A user close/Esc
/// resolves <see cref="ProxyChoice.Cancel"/> (no write); a token cancellation
/// closes the window first and only then cancels the returned task, so callers
/// never treat a still-visible window as resolved. Every view operation runs on
/// the UI dispatcher, so cancellation can never call Window.Close from a worker
/// thread.
/// </summary>
public sealed class ProxyPromptCoordinator : IDisposable
{
    private readonly IUiDispatcher _dispatcher;
    private readonly Func<IProxyPromptView> _viewFactory;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _disposed;

    public ProxyPromptCoordinator(IUiDispatcher dispatcher, Func<IProxyPromptView> viewFactory)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(viewFactory);

        _dispatcher = dispatcher;
        _viewFactory = viewFactory;
    }

    public async Task<ProxyChoice> ConfirmAsync(ProxyPrompt prompt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        ObjectDisposedException.ThrowIf(_disposed, this);

        cancellationToken.ThrowIfCancellationRequested();

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await ShowPromptAsync(prompt, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _gate.Dispose();
    }

    private async Task<ProxyChoice> ShowPromptAsync(
        ProxyPrompt prompt,
        CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource<ProxyChoice>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var state = new PromptState();
        IProxyPromptView? view = null;

        void ResolveCanceled()
        {
            lock (state.Gate)
            {
                if (state.Resolved)
                {
                    return;
                }

                state.Resolved = true;
            }

            completion.TrySetCanceled(cancellationToken);
        }

        void ResolveChoice(ProxyChoice choice)
        {
            lock (state.Gate)
            {
                if (state.Resolved)
                {
                    return;
                }

                state.Resolved = true;
            }

            completion.TrySetResult(choice);
        }

        void ResolveClosed()
        {
            // A closed window is gone; a later queued close is a no-op.
            Volatile.Write(ref state.ViewClosed, 1);

            if (Volatile.Read(ref state.CancellationRequested) != 0)
            {
                ResolveCanceled();
                return;
            }

            ProxyChoice? pending;
            lock (state.Gate)
            {
                pending = state.PendingChoice;
            }

            ResolveChoice(pending ?? ProxyChoice.Cancel);
        }

        void CloseView()
        {
            // Runs on the dispatcher only: WPF windows are thread-affine.
            var current = Volatile.Read(ref view);
            if (current is null || Volatile.Read(ref state.ViewClosed) != 0)
            {
                return;
            }

            if (Interlocked.Exchange(ref state.CloseRequested, 1) != 0)
            {
                return;
            }

            try
            {
                current.ClosePrompt();
            }
            catch (InvalidOperationException)
            {
                // The window was already closed; Closed has resolved the task.
            }
        }

        void RequestClose() => _dispatcher.Post(CloseView);

        // Register before the view exists. A token cancellation can therefore never
        // land in a gap between window setup and completion registration where it
        // would have to close the window on the calling (worker) thread.
        using var registration = cancellationToken.Register(() =>
        {
            Volatile.Write(ref state.CancellationRequested, 1);
            RequestClose();
        });

        await _dispatcher.InvokeAsync(() =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                ResolveCanceled();
                return;
            }

            var created = _viewFactory();
            Volatile.Write(ref view, created);
            created.Closed += (_, _) => ResolveClosed();
            created.ChoiceSelected += choice =>
            {
                lock (state.Gate)
                {
                    if (state.Resolved)
                    {
                        return;
                    }

                    state.PendingChoice = choice;
                }

                RequestClose();
            };
            created.ShowPrompt(prompt);

            // The token may have cancelled while the view was being created; that
            // callback ran before the view was assigned, so close it now. Still on
            // the dispatcher, and Closed settles the cancellation.
            if (Volatile.Read(ref state.CancellationRequested) != 0)
            {
                RequestClose();
            }
        }).ConfigureAwait(false);

        return await completion.Task.ConfigureAwait(false);
    }

    private sealed class PromptState
    {
        public object Gate { get; } = new();

        public bool Resolved { get; set; }

        public ProxyChoice? PendingChoice { get; set; }

        public int CancellationRequested;

        public int CloseRequested;

        public int ViewClosed;
    }
}
