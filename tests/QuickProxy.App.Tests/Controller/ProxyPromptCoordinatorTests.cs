using QuickProxy.App.Services;
using QuickProxy.App.Tests.Fakes;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Tests.Controller;

public sealed class ProxyPromptCoordinatorTests
{
    private static readonly ProxyPrompt Prompt = new(
        Revision: 7,
        Observed: new ProxySnapshot(true, "external.example:8080", false),
        DesiredServer: "127.0.0.1:7890",
        EnableAfterChoice: false);

    [Fact]
    public async Task TokenCancellationBetweenViewSetupAndCompletionClosesOnlyOnDispatcherOnce()
    {
        using var dispatcher = new QueuedDispatcher { DeferInvokeCompletion = true };
        var view = new FakePromptView();
        var coordinator = new ProxyPromptCoordinator(dispatcher, () => view);
        using var cancellation = new CancellationTokenSource();

        var task = coordinator.ConfirmAsync(Prompt, cancellation.Token);
        try
        {
            dispatcher.Pump();
            Assert.Equal(1, view.ShowCount);
            Assert.Equal(dispatcher.DispatcherThreadId, Assert.Single(view.ShowThreadIds));

            cancellation.Cancel();
            Assert.Equal(0, view.CloseCount);

            // Only the dispatcher may close the window. The cancellation lands
            // while the InvokeAsync task is still pending, exactly like a cancel
            // between window setup and the completion registration.
            dispatcher.Pump();
            Assert.Equal(1, view.CloseCount);
            Assert.Equal(dispatcher.DispatcherThreadId, Assert.Single(view.CloseThreadIds));

            dispatcher.CompleteDeferredInvokes();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);

            // A late user choice after cancellation must not resolve twice or
            // close the window a second time.
            view.RaiseChoice(ProxyChoice.UseSaved);
            dispatcher.Pump();
            Assert.Equal(1, view.CloseCount);
            Assert.Equal(dispatcher.DispatcherThreadId, Assert.Single(view.CloseThreadIds));
        }
        finally
        {
            dispatcher.CompleteDeferredInvokes();
        }
    }

    [Fact]
    public async Task CancellationSettlesOnlyAfterTheViewActuallyRaisesClosed()
    {
        using var dispatcher = new QueuedDispatcher();
        var view = new FakePromptView { DeferClosedEvent = true };
        var coordinator = new ProxyPromptCoordinator(dispatcher, () => view);
        using var cancellation = new CancellationTokenSource();

        var task = coordinator.ConfirmAsync(Prompt, cancellation.Token);
        dispatcher.Pump();
        Assert.Equal(1, view.ShowCount);

        cancellation.Cancel();
        dispatcher.Pump();
        Assert.Equal(1, view.CloseCount);
        Assert.False(view.ClosedRaised);
        Assert.False(task.IsCompleted);

        // The window has been asked to close, but the coordinator must not report
        // cancellation until WPF has actually closed it.
        dispatcher.Post(view.RaiseClosed);
        dispatcher.Pump();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.True(view.ClosedRaised);
    }

    [Fact]
    public async Task CancellationBeforeDispatcherRunsNeverShowsView()
    {
        using var dispatcher = new QueuedDispatcher(startPaused: true);
        var view = new FakePromptView();
        var coordinator = new ProxyPromptCoordinator(dispatcher, () => view);
        using var cancellation = new CancellationTokenSource();

        var task = coordinator.ConfirmAsync(Prompt, cancellation.Token);
        cancellation.Cancel();
        dispatcher.Resume();
        dispatcher.Pump();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.Equal(0, view.ShowCount);
        Assert.Equal(0, view.CloseCount);
    }

    [Fact]
    public async Task ChoiceSelectionClosesViewAndReturnsChoice()
    {
        var view = new FakePromptView();
        var coordinator = new ProxyPromptCoordinator(new ImmediateDispatcher(), () => view);

        var task = coordinator.ConfirmAsync(Prompt, CancellationToken.None);

        Assert.True(view.ShowCount == 1);
        view.RaiseChoice(ProxyChoice.UseSaved);
        var choice = await task;

        Assert.Equal(ProxyChoice.UseSaved, choice);
        Assert.Equal(1, view.CloseCount);
    }

    [Fact]
    public async Task UserWindowCloseReturnsCancelWithoutRestoring()
    {
        var view = new FakePromptView();
        var coordinator = new ProxyPromptCoordinator(new ImmediateDispatcher(), () => view);

        var task = coordinator.ConfirmAsync(Prompt, CancellationToken.None);
        view.RaiseUserClose();

        Assert.Equal(ProxyChoice.Cancel, await task);
        Assert.Equal(1, view.CloseCount);
    }

    [Fact]
    public async Task TokenCancellationClosesViewBeforeTaskCompletes()
    {
        var view = new FakePromptView();
        var coordinator = new ProxyPromptCoordinator(new ImmediateDispatcher(), () => view);
        using var cancellation = new CancellationTokenSource();

        var task = coordinator.ConfirmAsync(Prompt, cancellation.Token);
        Assert.Equal(1, view.ShowCount);

        var taskCompleted = false;
        _ = task.ContinueWith(
            _ => taskCompleted = true,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

        cancellation.Cancel();

        Assert.False(taskCompleted);
        Assert.Equal(1, view.CloseCount);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
    }

    [Fact]
    public async Task AlreadyCancelledTokenDoesNotShowView()
    {
        var view = new FakePromptView();
        var coordinator = new ProxyPromptCoordinator(new ImmediateDispatcher(), () => view);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => coordinator.ConfirmAsync(Prompt, cancellation.Token));

        Assert.Equal(0, view.ShowCount);
    }

    [Fact]
    public async Task SecondPromptDoesNotShowBeforeFirstCloses()
    {
        var dispatcher = new ImmediateDispatcher();
        var views = new List<FakePromptView>();
        var factoryCalls = 0;
        var secondShown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var coordinator = new ProxyPromptCoordinator(dispatcher, () =>
        {
            factoryCalls++;
            var view = new FakePromptView();
            views.Add(view);
            if (views.Count == 2)
            {
                secondShown.TrySetResult();
            }

            return view;
        });

        var first = coordinator.ConfirmAsync(Prompt, CancellationToken.None);
        var second = coordinator.ConfirmAsync(Prompt, CancellationToken.None);

        Assert.Single(views);
        views[0].RaiseChoice(ProxyChoice.KeepCurrent);
        Assert.Equal(ProxyChoice.KeepCurrent, await first);

        var winner = await Task.WhenAny(secondShown.Task, Task.Delay(TimeSpan.FromSeconds(2)));
        Assert.Same(secondShown.Task, winner);
        views[1].RaiseChoice(ProxyChoice.Cancel);
        Assert.Equal(ProxyChoice.Cancel, await second);
        Assert.Equal(2, factoryCalls);
    }
}
