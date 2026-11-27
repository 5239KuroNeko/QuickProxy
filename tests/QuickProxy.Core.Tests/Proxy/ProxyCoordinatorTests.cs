using QuickProxy.Core.Contracts;
using QuickProxy.Core.Proxy;

namespace QuickProxy.Core.Tests.Proxy;

public sealed class ProxyCoordinatorTests
{
    private const string OtherServer = "other:8080";

    [Fact]
    public async Task UnchangedMonitorTickKeepsPendingPrompt()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(true, OtherServer, false);

        var refresh = harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        var first = await harness.Prompter.WaitForCallAsync(1);

        harness.Monitor.RaiseChanged();
        await harness.DrainMonitorRefreshAsync();

        Assert.False(first.Token.IsCancellationRequested);
        Assert.Single(harness.Prompter.Calls);
        Assert.Equal(1, harness.Prompter.Active);

        harness.Prompter.Answer(1, ProxyChoice.KeepCurrent);
        await refresh;
    }

    [Fact]
    public async Task SavedAddressChangeInvalidatesPendingPrompt()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(true, OtherServer, false);

        var first = harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        var firstCall = await harness.Prompter.WaitForCallAsync(1);

        var second = harness.Coordinator.RefreshAsync(harness.AlternateEndpoint, CancellationToken.None);
        var secondCall = await harness.Prompter.WaitForCallAsync(2);

        Assert.True(firstCall.Token.IsCancellationRequested);
        Assert.Equal(harness.AlternateEndpoint.ServerAddress, secondCall.Prompt.DesiredServer);

        harness.Prompter.Answer(2, ProxyChoice.KeepCurrent);
        await Task.WhenAll(first, second);

        Assert.Empty(harness.System.Writes);
    }

    [Fact]
    public async Task StartupDifferencePrompts()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(true, OtherServer, false);

        var refresh = harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        var call = await harness.Prompter.WaitForCallAsync(1);

        Assert.False(call.Prompt.EnableAfterChoice);
        Assert.Equal(new ProxySnapshot(true, OtherServer, false), call.Prompt.Observed);
        Assert.Equal(harness.DesiredServer, call.Prompt.DesiredServer);
        Assert.Empty(harness.System.Writes);

        harness.Prompter.Answer(1, ProxyChoice.KeepCurrent);
        await refresh;

        Assert.Single(harness.Prompter.Calls);
        Assert.Empty(harness.System.Writes);
        Assert.Contains($"snapshot:True:{OtherServer}", harness.Events);
    }

    [Fact]
    public async Task ExternalDisableNeverEnables()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(true, OtherServer, false);

        var refresh = harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        await harness.Prompter.WaitForCallAsync(1);

        harness.System.Snapshot = new ProxySnapshot(false, OtherServer, false);
        harness.Monitor.RaiseChanged();

        await harness.DrainMonitorRefreshAsync();
        await refresh;

        Assert.True(harness.Prompter.Calls[0].Token.IsCancellationRequested);
        Assert.Empty(harness.System.Writes);
        Assert.Contains($"snapshot:False:{OtherServer}", harness.Events);
    }

    [Fact]
    public async Task EnableDifferentAddressAsksBeforeWrite()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(false, OtherServer, false);

        var toggle = harness.Coordinator.ToggleAsync(harness.Endpoint, CancellationToken.None);
        var call = await harness.Prompter.WaitForCallAsync(1);

        Assert.True(call.Prompt.EnableAfterChoice);
        Assert.False(call.Prompt.Observed.Enabled);
        Assert.Empty(harness.System.Writes);

        harness.Prompter.Answer(1, ProxyChoice.UseSaved);
        await toggle;
        await harness.DrainMonitorRefreshAsync();

        Assert.Equal(
            new[] { new SystemProxyWrite(true, harness.DesiredServer) },
            harness.System.Writes);
        Assert.True(harness.System.Snapshot.Enabled);
        Assert.Equal(harness.DesiredServer, harness.System.Snapshot.Server);
        Assert.Single(harness.Prompter.Calls);
    }

    [Fact]
    public async Task EnableKeepCurrentDoesNotImmediatelyPromptRestore()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(false, OtherServer, false);

        var toggle = harness.Coordinator.ToggleAsync(harness.Endpoint, CancellationToken.None);
        await harness.Prompter.WaitForCallAsync(1);
        harness.Prompter.Answer(1, ProxyChoice.KeepCurrent);
        await toggle;

        var monitorRefresh = harness.Coordinator.PendingMonitorRefresh;
        Assert.NotNull(monitorRefresh);
        await monitorRefresh.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(
            new[] { new SystemProxyWrite(true, null) },
            harness.System.Writes);
        Assert.Single(harness.Prompter.Calls);
        Assert.True(harness.System.Snapshot.Enabled);
        Assert.Equal(OtherServer, harness.System.Snapshot.Server);
    }

    [Fact]
    public async Task KeepDoesNotChangeSavedOrSystem()
    {
        using var harness = new ProxyCoordinatorHarness();
        var observed = new ProxySnapshot(true, OtherServer, false);
        harness.System.Snapshot = observed;

        var refresh = harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        await harness.Prompter.WaitForCallAsync(1);
        harness.Prompter.Answer(1, ProxyChoice.KeepCurrent);
        await refresh;

        Assert.Empty(harness.System.Writes);
        Assert.Equal(observed, harness.System.Snapshot);

        await harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);

        Assert.Single(harness.Prompter.Calls);
        Assert.Equal(observed, harness.System.Snapshot);
    }

    [Fact]
    public async Task SameDifferencePromptsOnce()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(true, OtherServer, false);

        var refresh = harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        await harness.Prompter.WaitForCallAsync(1);
        harness.Prompter.Answer(1, ProxyChoice.KeepCurrent);
        await refresh;

        harness.Monitor.RaiseChanged();
        await harness.DrainMonitorRefreshAsync();
        await harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);

        Assert.Single(harness.Prompter.Calls);
        Assert.Empty(harness.System.Writes);
    }

    [Fact]
    public async Task NewDifferenceAndReenablePromptAgain()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(true, "one:1", false);

        var first = harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        await harness.Prompter.WaitForCallAsync(1);
        harness.Prompter.Answer(1, ProxyChoice.KeepCurrent);
        await first;

        harness.System.Snapshot = new ProxySnapshot(true, "two:2", false);
        harness.Monitor.RaiseChanged();
        var secondWork = harness.Coordinator.PendingMonitorRefresh!;
        await harness.Prompter.WaitForCallAsync(2);
        harness.Prompter.Answer(2, ProxyChoice.KeepCurrent);
        await secondWork;

        harness.System.Snapshot = new ProxySnapshot(false, "two:2", false);
        harness.Monitor.RaiseChanged();
        await harness.DrainMonitorRefreshAsync();

        harness.System.Snapshot = new ProxySnapshot(true, "one:1", false);
        harness.Monitor.RaiseChanged();
        var thirdWork = harness.Coordinator.PendingMonitorRefresh!;
        await harness.Prompter.WaitForCallAsync(3);
        harness.Prompter.Answer(3, ProxyChoice.Cancel);
        await thirdWork;

        Assert.Equal(3, harness.Prompter.PromptCount);
        Assert.False(harness.Prompter.Calls[2].Prompt.EnableAfterChoice);
        Assert.Empty(harness.System.Writes);
    }

    [Fact]
    public async Task StaleConfirmationNeverWrites()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(true, OtherServer, false);
        var promptCount = 0;
        harness.Prompter.Handler = (_, _) =>
        {
            if (Interlocked.Increment(ref promptCount) == 1)
            {
                // The external state changes while the user is confirming.
                harness.System.Snapshot = new ProxySnapshot(true, "external:9999", false);
                harness.Monitor.RaiseChanged();
                return Task.FromResult(ProxyChoice.UseSaved);
            }

            return Task.FromResult(ProxyChoice.KeepCurrent);
        };

        await harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        await harness.DrainMonitorRefreshAsync();

        Assert.Equal(2, harness.Prompter.PromptCount);
        Assert.Equal("external:9999", harness.Prompter.Calls[1].Prompt.Observed.Server);
        Assert.True(harness.Prompter.Calls[0].Token.IsCancellationRequested);
        Assert.Empty(harness.System.Writes);
    }

    [Fact]
    public async Task OnlyOnePromptDuringBurst()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(true, "one:1", false);

        var first = harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        await harness.Prompter.WaitForCallAsync(1);

        harness.System.Snapshot = new ProxySnapshot(true, "two:2", false);
        harness.Monitor.RaiseChanged();
        var second = harness.Coordinator.PendingMonitorRefresh!;
        await harness.Prompter.WaitForCallAsync(2);

        harness.System.Snapshot = new ProxySnapshot(true, "three:3", false);
        harness.Monitor.RaiseChanged();
        var third = harness.Coordinator.PendingMonitorRefresh!;
        await harness.Prompter.WaitForCallAsync(3);

        harness.Prompter.Answer(3, ProxyChoice.KeepCurrent);
        await Task.WhenAll(first, second, third);

        Assert.Equal(1, harness.Prompter.MaxActive);
        Assert.Equal(3, harness.Prompter.PromptCount);
        Assert.Equal("three:3", harness.Prompter.Calls[2].Prompt.Observed.Server);
        Assert.Empty(harness.System.Writes);
    }

    [Fact]
    public async Task OwnWritesDoNotLoop()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(true, OtherServer, false);

        var refresh = harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        await harness.Prompter.WaitForCallAsync(1);
        harness.Prompter.Answer(1, ProxyChoice.UseSaved);
        await refresh;
        await harness.DrainMonitorRefreshAsync();

        Assert.Single(harness.Prompter.Calls);
        Assert.Equal(
            new[] { new SystemProxyWrite(null, harness.DesiredServer) },
            harness.System.Writes);
        Assert.True(harness.System.Snapshot.Enabled);
    }

    [Fact]
    public async Task ReadFailurePropagates()
    {
        using var harness = new ProxyCoordinatorHarness();
        var failure = new IOException("registry unavailable");
        harness.System.ReadException = failure;

        var thrown = await Assert.ThrowsAsync<IOException>(
            () => harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None));

        Assert.Same(failure, thrown);
        Assert.Contains(harness.Events, entry => entry.StartsWith("failed:IOException", StringComparison.Ordinal));
        Assert.DoesNotContain(harness.Events, entry => entry.StartsWith("snapshot:", StringComparison.Ordinal));
        Assert.Equal(0, harness.Prompter.PromptCount);
    }

    [Fact]
    public async Task OldReadCannotOverwriteNewerSnapshot()
    {
        using var harness = new ProxyCoordinatorHarness();
        var olderRead = new TaskCompletionSource<ProxySnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reads = 0;
        harness.System.ReadHandler = _ =>
            Interlocked.Increment(ref reads) == 1
                ? olderRead.Task
                : Task.FromResult(new ProxySnapshot(false, string.Empty, false));

        var older = harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        var newer = harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        await newer;

        olderRead.SetResult(new ProxySnapshot(true, OtherServer, false));
        await older;

        Assert.Single(harness.Events);
        Assert.Equal("snapshot:False:", harness.Events[0]);
        Assert.Equal(0, harness.Prompter.PromptCount);
    }

    [Fact]
    public async Task OldReadCannotOverwriteNewerReadFailure()
    {
        using var harness = new ProxyCoordinatorHarness();
        var olderRead = new TaskCompletionSource<ProxySnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reads = 0;
        harness.System.ReadHandler = _ =>
            Interlocked.Increment(ref reads) == 1
                ? olderRead.Task
                : Task.FromException<ProxySnapshot>(new IOException("newer failure"));

        var older = harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        await Assert.ThrowsAsync<IOException>(
            () => harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None));

        olderRead.SetResult(new ProxySnapshot(true, OtherServer, false));
        await older;

        Assert.Single(harness.Events);
        Assert.StartsWith("failed:IOException", harness.Events[0], StringComparison.Ordinal);
        Assert.Equal(0, harness.Prompter.PromptCount);
    }

    [Fact]
    public async Task OnlyAddressRestoreNeverSetsEnabled()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(true, OtherServer, false);

        var refresh = harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        await harness.Prompter.WaitForCallAsync(1);
        harness.Prompter.Answer(1, ProxyChoice.UseSaved);
        await refresh;
        await harness.DrainMonitorRefreshAsync();

        Assert.Equal(
            new[] { new SystemProxyWrite(null, harness.DesiredServer) },
            harness.System.Writes);
        Assert.True(harness.System.Snapshot.Enabled);
        Assert.Equal(harness.DesiredServer, harness.System.Snapshot.Server);
    }

    [Fact]
    public async Task CanceledRefreshDoesNotMarkDifferenceHandled()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(true, OtherServer, false);
        using var cancellation = new CancellationTokenSource();

        var refresh = harness.Coordinator.RefreshAsync(harness.Endpoint, cancellation.Token);
        await harness.Prompter.WaitForCallAsync(1);
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => refresh);
        Assert.True(harness.Prompter.Calls[0].Token.IsCancellationRequested);

        var second = harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        await harness.Prompter.WaitForCallAsync(2);
        harness.Prompter.Answer(2, ProxyChoice.KeepCurrent);
        await second;

        Assert.Equal(2, harness.Prompter.PromptCount);
        Assert.Empty(harness.System.Writes);
    }

    [Fact]
    public async Task PromptDoesNotBlockWriteGate()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.AfterWrite = null;
        harness.System.Snapshot = new ProxySnapshot(true, OtherServer, false);

        var refresh = harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        await harness.Prompter.WaitForCallAsync(1);

        await harness.Coordinator.ToggleAsync(harness.Endpoint, CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(
            new[] { new SystemProxyWrite(false, null) },
            harness.System.Writes);
        Assert.Equal(1, harness.Prompter.Active);

        harness.Prompter.Answer(1, ProxyChoice.KeepCurrent);
        await refresh;

        Assert.Equal(1, harness.Prompter.PromptCount);
    }

    [Fact]
    public async Task EmptyServerEnablesUsingSavedAddress()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(false, string.Empty, false);

        await harness.Coordinator.ToggleAsync(harness.Endpoint, CancellationToken.None);
        await harness.DrainMonitorRefreshAsync();

        Assert.Equal(
            new[] { new SystemProxyWrite(true, harness.DesiredServer) },
            harness.System.Writes);
        Assert.Equal(0, harness.Prompter.PromptCount);
        Assert.True(harness.System.Snapshot.Enabled);
    }

    [Fact]
    public async Task EquivalentSystemAddressEnablesWithoutPrompt()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(
            false,
            $"http={harness.DesiredServer};https={harness.DesiredServer}",
            false);

        await harness.Coordinator.ToggleAsync(harness.Endpoint, CancellationToken.None);
        await harness.DrainMonitorRefreshAsync();

        Assert.Equal(
            new[] { new SystemProxyWrite(true, null) },
            harness.System.Writes);
        Assert.Equal(0, harness.Prompter.PromptCount);
        Assert.True(harness.System.Snapshot.Enabled);
    }

    [Fact]
    public async Task ToggleDisablesAndPreservesServer()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(true, harness.DesiredServer, false);

        await harness.Coordinator.ToggleAsync(harness.Endpoint, CancellationToken.None);
        await harness.DrainMonitorRefreshAsync();

        Assert.Equal(
            new[] { new SystemProxyWrite(false, null) },
            harness.System.Writes);
        Assert.False(harness.System.Snapshot.Enabled);
        Assert.Equal(harness.DesiredServer, harness.System.Snapshot.Server);
        Assert.Equal(0, harness.Prompter.PromptCount);
    }

    [Fact]
    public async Task NormalExitDisablesOnlyAndPreservesServer()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(true, harness.DesiredServer, false);

        var exited = await harness.Coordinator.TryExitAsync(CancellationToken.None);
        await harness.DrainMonitorRefreshAsync();

        Assert.True(exited);
        Assert.Equal(
            new[] { new SystemProxyWrite(false, null) },
            harness.System.Writes);
        Assert.False(harness.System.Snapshot.Enabled);
        Assert.Equal(harness.DesiredServer, harness.System.Snapshot.Server);
        Assert.Equal(0, harness.Prompter.PromptCount);
    }

    [Fact]
    public async Task ExitFailureReturnsFalseAndCanRetry()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(true, harness.DesiredServer, false);
        harness.System.WriteException = new IOException("write failed");

        var first = await harness.Coordinator.TryExitAsync(CancellationToken.None);

        Assert.False(first);
        Assert.NotNull(harness.Coordinator.LastExitFailure);
        Assert.False(harness.Monitor.Disposed);
        await harness.DrainMonitorRefreshAsync();

        harness.System.WriteException = null;
        var second = await harness.Coordinator.TryExitAsync(CancellationToken.None);

        Assert.True(second);
        Assert.False(harness.System.Snapshot.Enabled);
        Assert.Equal(harness.DesiredServer, harness.System.Snapshot.Server);
        Assert.Equal(2, harness.System.Writes.Count);
        Assert.Equal(new SystemProxyWrite(false, null), harness.System.Writes[0]);
        Assert.Equal(new SystemProxyWrite(false, null), harness.System.Writes[1]);
    }

    [Fact]
    public async Task ExitThenLateUseSavedNeverWritesRestoreAddress()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(true, OtherServer, false);
        var lateChoice = new TaskCompletionSource<ProxyChoice>(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Prompter.Handler = (_, _) => lateChoice.Task;

        var refresh = harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        await harness.Prompter.WaitForCallAsync(1);

        var exited = await harness.Coordinator.TryExitAsync(CancellationToken.None);
        Assert.True(exited);

        lateChoice.SetResult(ProxyChoice.UseSaved);
        await refresh;
        await harness.DrainMonitorRefreshAsync();

        Assert.Equal(
            new[] { new SystemProxyWrite(false, null) },
            harness.System.Writes);
        Assert.DoesNotContain(harness.System.Writes, write => write.Server == harness.DesiredServer);
    }

    [Fact]
    public async Task MonitorRestoreWriteFailureSurfacesOperationFailed()
    {
        using var harness = new ProxyCoordinatorHarness();
        await harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        harness.System.Snapshot = new ProxySnapshot(true, OtherServer, false);
        harness.System.WriteException = new IOException("restore write failed");

        harness.Monitor.RaiseChanged();
        var work = harness.Coordinator.PendingMonitorRefresh!;
        await harness.Prompter.WaitForCallAsync(1);
        harness.Prompter.Answer(1, ProxyChoice.UseSaved);
        await work;

        var failure = Assert.Single(harness.OperationFailures);
        Assert.IsType<IOException>(failure);
        Assert.Single(harness.System.Writes);
        Assert.Equal(new SystemProxyWrite(null, harness.DesiredServer), harness.System.Writes[0]);
    }

    [Fact]
    public async Task MonitorReadFailureOnlyPublishesReadFailed()
    {
        using var harness = new ProxyCoordinatorHarness();
        await harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        harness.System.ReadException = new IOException("read failed");

        harness.Monitor.RaiseChanged();
        await harness.Coordinator.PendingMonitorRefresh!;

        Assert.StartsWith(
            "failed:IOException",
            harness.Events[^1],
            StringComparison.Ordinal);
        Assert.Empty(harness.OperationFailures);
        Assert.Empty(harness.System.Writes);
    }

    [Fact]
    public async Task ToggleReadFailurePropagates()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.ReadException = new IOException("cannot read");

        await Assert.ThrowsAsync<IOException>(
            () => harness.Coordinator.ToggleAsync(harness.Endpoint, CancellationToken.None));

        Assert.Contains(harness.Events, entry => entry.StartsWith("failed:IOException", StringComparison.Ordinal));
        Assert.Empty(harness.System.Writes);
    }

    [Fact]
    public async Task ReturnToHandledAddressAfterExternalChangePromptsAgain()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(true, "one:1", false);

        var first = harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        await harness.Prompter.WaitForCallAsync(1);
        harness.Prompter.Answer(1, ProxyChoice.KeepCurrent);
        await first;

        harness.System.Snapshot = new ProxySnapshot(true, "two:2", false);
        harness.Monitor.RaiseChanged();
        var secondWork = harness.Coordinator.PendingMonitorRefresh!;
        await harness.Prompter.WaitForCallAsync(2);

        harness.System.Snapshot = new ProxySnapshot(true, "one:1", false);
        harness.Monitor.RaiseChanged();
        var thirdWork = harness.Coordinator.PendingMonitorRefresh!;
        await harness.Prompter.WaitForCallAsync(3);

        Assert.True(harness.Prompter.Calls[1].Token.IsCancellationRequested);
        Assert.Equal("one:1", harness.Prompter.Calls[2].Prompt.Observed.Server);

        harness.Prompter.Answer(3, ProxyChoice.KeepCurrent);
        await Task.WhenAll(secondWork, thirdWork);

        Assert.Equal(3, harness.Prompter.PromptCount);
        Assert.Empty(harness.System.Writes);
    }

    [Fact]
    public async Task ExitDuringWriteRereadAbortsStaleRestoreWrite()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(true, OtherServer, false);

        var refresh = harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        await harness.Prompter.WaitForCallAsync(1);

        var gate = RereadGate();
        harness.System.ReadHandler = HoldRead(1, gate, () => harness.System.Snapshot);
        harness.Prompter.Answer(1, ProxyChoice.UseSaved);
        await gate.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var exit = harness.Coordinator.TryExitAsync(CancellationToken.None);
        gate.Reread.SetResult(new ProxySnapshot(true, OtherServer, false));

        Assert.True(await exit.WaitAsync(TimeSpan.FromSeconds(5)));
        await refresh.WaitAsync(TimeSpan.FromSeconds(5));
        await harness.DrainMonitorRefreshAsync();

        Assert.Equal(
            new[] { new SystemProxyWrite(false, null) },
            harness.System.Writes);
    }

    [Fact]
    public async Task SavedEndpointChangeDuringWriteRereadAbortsStaleRestoreWrite()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(true, OtherServer, false);

        var refresh = harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        await harness.Prompter.WaitForCallAsync(1);
        harness.Prompter.Handler = (_, _) => Task.FromResult(ProxyChoice.KeepCurrent);

        var reread = new TaskCompletionSource<ProxySnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        var rereadStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var alternateRead = new TaskCompletionSource<ProxySnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        var alternateReadStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reads = 0;
        harness.System.ReadHandler = _ =>
        {
            var read = Interlocked.Increment(ref reads);
            if (read == 1)
            {
                rereadStarted.TrySetResult(true);
                return reread.Task;
            }

            if (read == 2)
            {
                alternateReadStarted.TrySetResult(true);
                return alternateRead.Task;
            }

            return Task.FromResult(harness.System.Snapshot);
        };

        harness.Prompter.Answer(1, ProxyChoice.UseSaved);
        await rereadStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // NoteEndpoint runs synchronously at the start of this refresh, so the
        // saved endpoint changes while the restore write is waiting on its reread.
        // Its own read is held too, otherwise that newer read would make the write
        // gate reread stale and mask the missing post-await state check.
        var alternate = harness.Coordinator.RefreshAsync(harness.AlternateEndpoint, CancellationToken.None);
        await alternateReadStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        reread.SetResult(new ProxySnapshot(true, OtherServer, false));

        // Let the restore decision finish while the alternate read is still held;
        // otherwise the newer read could publish first and make the gate reread
        // stale, which would hide the missing post-await state check.
        await refresh.WaitAsync(TimeSpan.FromSeconds(5));
        alternateRead.SetResult(new ProxySnapshot(true, OtherServer, false));
        await alternate.WaitAsync(TimeSpan.FromSeconds(5));
        await harness.DrainMonitorRefreshAsync();

        Assert.Equal(2, harness.Prompter.PromptCount);
        Assert.Empty(harness.System.Writes);
    }

    [Fact]
    public async Task SavedEndpointChangeDuringToggleRereadAbortsStaleEnableWrite()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(false, string.Empty, false);

        var reread = new TaskCompletionSource<ProxySnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        var rereadStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var alternateRead = new TaskCompletionSource<ProxySnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        var alternateReadStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reads = 0;
        harness.System.ReadHandler = _ =>
        {
            var read = Interlocked.Increment(ref reads);
            if (read == 2)
            {
                rereadStarted.TrySetResult(true);
                return reread.Task;
            }

            if (read == 3)
            {
                alternateReadStarted.TrySetResult(true);
                return alternateRead.Task;
            }

            return Task.FromResult(harness.System.Snapshot);
        };

        var toggle = harness.Coordinator.ToggleAsync(harness.Endpoint, CancellationToken.None);
        await rereadStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var alternate = harness.Coordinator.RefreshAsync(harness.AlternateEndpoint, CancellationToken.None);
        await alternateReadStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        reread.SetResult(new ProxySnapshot(false, string.Empty, false));

        // Finish the toggle decision before the alternate read publishes so the
        // gate reread cannot be discarded merely because a newer read exists.
        await toggle.WaitAsync(TimeSpan.FromSeconds(5));
        alternateRead.SetResult(new ProxySnapshot(false, string.Empty, false));
        await alternate.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Empty(harness.System.Writes);
        Assert.Equal(0, harness.Prompter.PromptCount);
    }

    [Fact]
    public async Task CancellationDuringWriteRereadPreventsWrite()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(false, string.Empty, false);
        using var cancellation = new CancellationTokenSource();

        var gate = RereadGate();
        harness.System.ReadHandler = HoldRead(2, gate, () => harness.System.Snapshot);
        var toggle = harness.Coordinator.ToggleAsync(harness.Endpoint, cancellation.Token);
        await gate.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));

        cancellation.Cancel();
        gate.Reread.SetResult(new ProxySnapshot(false, string.Empty, false));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => toggle.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Empty(harness.System.Writes);
    }

    [Fact]
    public async Task DisposeDuringWriteRereadPreventsWrite()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(false, string.Empty, false);

        var gate = RereadGate();
        harness.System.ReadHandler = HoldRead(2, gate, () => harness.System.Snapshot);
        var toggle = harness.Coordinator.ToggleAsync(harness.Endpoint, CancellationToken.None);
        await gate.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));

        harness.Coordinator.Dispose();
        gate.Reread.SetResult(new ProxySnapshot(false, string.Empty, false));
        await toggle.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Empty(harness.System.Writes);
    }

    [Fact]
    public async Task CanceledOverlappingExitDoesNotUndoTerminalSuppression()
    {
        using var harness = new ProxyCoordinatorHarness();
        harness.System.Snapshot = new ProxySnapshot(false, harness.DesiredServer, false);
        await harness.Coordinator.RefreshAsync(harness.Endpoint, CancellationToken.None);
        harness.System.AfterWrite = null;

        var verifyRead = new TaskCompletionSource<ProxySnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        var verifyStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reads = 0;
        harness.System.ReadHandler = _ =>
        {
            if (Interlocked.Increment(ref reads) == 1)
            {
                verifyStarted.TrySetResult(true);
                return verifyRead.Task;
            }

            return Task.FromResult(harness.System.Snapshot);
        };

        var firstExit = harness.Coordinator.TryExitAsync(CancellationToken.None);
        await verifyStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        using var secondCancellation = new CancellationTokenSource();
        var secondExit = harness.Coordinator.TryExitAsync(secondCancellation.Token);
        secondCancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => secondExit.WaitAsync(TimeSpan.FromSeconds(5)));

        verifyRead.SetResult(new ProxySnapshot(false, harness.DesiredServer, false));
        Assert.True(await firstExit.WaitAsync(TimeSpan.FromSeconds(5)));

        harness.System.Snapshot = new ProxySnapshot(true, OtherServer, false);
        harness.Monitor.RaiseChanged();
        var monitorRefresh = harness.Coordinator.PendingMonitorRefresh!;
        await Task.WhenAny(monitorRefresh, Task.Delay(TimeSpan.FromSeconds(2)));

        Assert.True(monitorRefresh.IsCompleted, "monitor refresh must stay suppressed after a successful exit");
        Assert.Equal(0, harness.Prompter.PromptCount);
        Assert.DoesNotContain(harness.System.Writes, write => write.Server == harness.DesiredServer);
    }

    private static (TaskCompletionSource<ProxySnapshot> Reread, TaskCompletionSource<bool> Started) RereadGate()
    {
        return (
            new TaskCompletionSource<ProxySnapshot>(TaskCreationOptions.RunContinuationsAsynchronously),
            new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously));
    }

    private static Func<CancellationToken, Task<ProxySnapshot>> HoldRead(
        int heldRead,
        (TaskCompletionSource<ProxySnapshot> Reread, TaskCompletionSource<bool> Started) gate,
        Func<ProxySnapshot> current)
    {
        var reads = 0;
        return _ =>
        {
            if (Interlocked.Increment(ref reads) == heldRead)
            {
                gate.Started.TrySetResult(true);
                return gate.Reread.Task;
            }

            return Task.FromResult(current());
        };
    }
}
