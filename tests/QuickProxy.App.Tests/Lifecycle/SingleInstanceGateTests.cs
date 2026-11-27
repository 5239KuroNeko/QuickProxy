using QuickProxy.App.Lifecycle;

namespace QuickProxy.App.Tests.Lifecycle;

public sealed class SingleInstanceGateTests
{
    [Fact]
    public async Task SecondGateCannotAcquirePrimary()
    {
        var scope = UniqueScope();
        await using var owner = new PrimaryGateOwner(scope);

        var (acquired, _) = await owner.ReadyAsync.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(acquired);

        var secondAcquired = await OnDedicatedThread(() =>
        {
            using var second = new SingleInstanceGate(scope);
            return second.TryAcquirePrimary();
        });

        Assert.False(secondAcquired);
    }

    [Fact]
    public async Task SecondGateSignalsPrimaryActivationListener()
    {
        var scope = UniqueScope();
        using var activated = new ManualResetEventSlim();
        await using var owner = new PrimaryGateOwner(
            scope,
            configure: gate => gate.StartActivationListener(activated.Set, CancellationToken.None));

        var (acquired, _) = await owner.ReadyAsync.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(acquired);

        var secondAcquired = await OnDedicatedThread(() =>
        {
            using var second = new SingleInstanceGate(scope);
            var secondaryAcquired = second.TryAcquirePrimary();
            if (!secondaryAcquired)
            {
                second.SignalActivation();
            }

            return secondaryAcquired;
        });

        Assert.False(secondAcquired);
        Assert.True(activated.Wait(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task DelayedListenerWorkerKeepsItsSynchronizationAliveUntilItExits()
    {
        var scope = UniqueScope();
        using var gate = new SingleInstanceGate(scope, TimeSpan.FromMilliseconds(150));
        Assert.True(gate.TryAcquirePrimary());

        using var waiting = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        gate.WaitForSignal = handles =>
        {
            waiting.Set();
            _ = release.Wait(TimeSpan.FromSeconds(10));
            return 1;
        };

        gate.StartActivationListener(static () => { }, CancellationToken.None);
        Assert.True(waiting.Wait(TimeSpan.FromSeconds(5)));

        try
        {
            // The bounded join expires while the worker is still inside the wait.
            // Disposal must leave the worker-owned wait handle and stop source
            // alive instead of freeing them under the live thread.
            gate.Dispose();

            Assert.False(gate.WorkerCompletion.IsCompleted);
            Assert.False(gate.WorkerToken.WaitHandle.SafeWaitHandle.IsClosed);
        }
        finally
        {
            release.Set();
        }

        await gate.WorkerCompletion.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task SecondaryActivationUsesIsolatedScopeAndListenerStopsWithoutLeaks()
    {
        var scope = UniqueScope();
        using var activated = new ManualResetEventSlim();
        var callbacks = 0;
        await using var owner = new PrimaryGateOwner(
            scope,
            configure: gate => gate.StartActivationListener(
                () =>
                {
                    Interlocked.Increment(ref callbacks);
                    activated.Set();
                },
                CancellationToken.None));

        var (acquired, primary) = await owner.ReadyAsync.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(acquired);

        var secondaryAcquired = await OnDedicatedThread(() =>
        {
            using var secondary = new SingleInstanceGate(scope);
            var secondaryAcquired = secondary.TryAcquirePrimary();
            if (!secondaryAcquired)
            {
                secondary.SignalActivation();
            }

            return secondaryAcquired;
        });

        Assert.False(secondaryAcquired);
        Assert.True(activated.Wait(TimeSpan.FromSeconds(5)));
        Assert.Equal(1, callbacks);

        // Disposing the primary on its acquiring thread releases ownership for a
        // later instance, and the listener thread owns its own shutdown.
        await owner.DisposeAsync();
        await primary.WorkerCompletion.WaitAsync(TimeSpan.FromSeconds(5));

        var reacquired = await OnDedicatedThread(() =>
        {
            using var later = new SingleInstanceGate(scope);
            return later.TryAcquirePrimary();
        });
        Assert.True(reacquired);
    }

    [Fact]
    public async Task OwnershipIsReleasedOnTheAcquiringThread()
    {
        var scope = UniqueScope();
        await using var owner = new PrimaryGateOwner(scope);
        var (acquired, _) = await owner.ReadyAsync.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(acquired);

        await owner.DisposeAsync();

        var reacquired = await OnDedicatedThread(() =>
        {
            using var later = new SingleInstanceGate(scope);
            return later.TryAcquirePrimary();
        });
        Assert.True(reacquired);
    }

    private static string UniqueScope() =>
        $"quickproxy-test-{Guid.NewGuid():N}";

    /// <summary>
    /// Runs the probe on a thread that is guaranteed not to be the owner thread:
    /// thread-pool work could otherwise be scheduled onto the thread that already
    /// owns the mutex, where a recursive WaitOne(0) would succeed.
    /// </summary>
    private static async Task<T> OnDedicatedThread<T>(Func<T> action)
    {
        var completion = new TaskCompletionSource<T>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                completion.TrySetResult(action());
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
            }
        })
        {
            IsBackground = true,
            Name = "QuickProxy test probe",
        };
        thread.Start();

        return await completion.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    /// <summary>
    /// Acquires the named mutex on a long-lived dedicated thread, like the WPF UI
    /// thread in production. An xUnit test thread can be torn down as soon as the
    /// test yields, which would abandon the mutex and make ownership checks race
    /// with thread termination instead of testing the gate.
    /// </summary>
    private sealed class PrimaryGateOwner : IAsyncDisposable
    {
        private readonly TaskCompletionSource<(bool Acquired, SingleInstanceGate Gate)> _ready =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ManualResetEventSlim _release = new();
        private readonly TaskCompletionSource _exited =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Thread _thread;
        private bool _disposed;

        public PrimaryGateOwner(
            string scope,
            Action<SingleInstanceGate>? configure = null)
        {
            _thread = new Thread(() =>
            {
                try
                {
                    using var gate = new SingleInstanceGate(scope);
                    var acquired = gate.TryAcquirePrimary();
                    if (acquired)
                    {
                        configure?.Invoke(gate);
                    }

                    _ready.TrySetResult((acquired, gate));
                    _ = _release.Wait(TimeSpan.FromSeconds(10));
                }
                finally
                {
                    _exited.TrySetResult();
                }
            })
            {
                IsBackground = true,
                Name = "QuickProxy test primary owner",
            };
            _thread.Start();
        }

        public Task<(bool Acquired, SingleInstanceGate Gate)> ReadyAsync => _ready.Task;

        public async ValueTask DisposeAsync()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _release.Set();
            await _exited.Task.WaitAsync(TimeSpan.FromSeconds(10));
            _release.Dispose();
        }
    }
}
