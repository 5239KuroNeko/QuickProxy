using QuickProxy.Windows.Proxy;

namespace QuickProxy.Windows.Tests.Proxy;

public sealed class RegistryProxyChangeNotifierTests
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(20);
    private static readonly TimeSpan JoinTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task MissingKeyFailureIsReportedOnceThenRetriesAndDeliversChanges()
    {
        var factory = new FakeNotificationSourceFactory();
        factory.FailNextOpen(new IOException("the key is missing"));
        var notifier = new RegistryProxyChangeNotifier(factory.Create, RetryDelay, JoinTimeout);
        var failures = new List<Exception>();
        var failed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var changed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        notifier.Failed += exception =>
        {
            lock (failures)
            {
                failures.Add(exception);
            }

            failed.TrySetResult(true);
        };
        notifier.Changed += (_, _) => changed.TrySetResult(true);

        try
        {
            notifier.Start();
            await failed.Task.WaitAsync(WaitTimeout);

            Assert.IsType<IOException>(Assert.Single(failures));
            await WaitUntilAsync(
                () => factory.LastSource is { ArmCount: > 0 },
                "the notifier should retry and arm the native source");

            factory.LastSource!.Emit();
            await changed.Task.WaitAsync(WaitTimeout);
            Assert.Single(failures);
        }
        finally
        {
            notifier.Dispose();
            await notifier.WorkerCompletion.WaitAsync(WaitTimeout);
        }
    }

    [Fact]
    public async Task RepeatedArmFailureIsReportedOncePerEpisode()
    {
        var factory = new FakeNotificationSourceFactory();
        var created = 0;
        factory.Configure = () => new FakeRegistryNotificationSource
        {
            ArmException = Interlocked.Increment(ref created) <= 3
                ? new IOException("native notification could not be armed")
                : null,
        };
        var notifier = new RegistryProxyChangeNotifier(factory.Create, RetryDelay, JoinTimeout);
        var failures = new List<Exception>();
        var changed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        notifier.Failed += exception =>
        {
            lock (failures)
            {
                failures.Add(exception);
            }
        };
        notifier.Changed += (_, _) => changed.TrySetResult(true);

        try
        {
            notifier.Start();
            await WaitUntilAsync(
                () => factory.SourceCount >= 4 && factory.LastSource is { ArmCount: > 0 },
                "the notifier should retry the failed native channel");

            Assert.Single(failures);
            factory.LastSource!.Emit();
            await changed.Task.WaitAsync(WaitTimeout);
        }
        finally
        {
            notifier.Dispose();
            await notifier.WorkerCompletion.WaitAsync(WaitTimeout);
        }
    }

    [Fact]
    public async Task SelfDisposeFromChangedCallbackStopsWorkerWithoutDeadlock()
    {
        var factory = new FakeNotificationSourceFactory();
        var notifier = new RegistryProxyChangeNotifier(factory.Create, RetryDelay, JoinTimeout);
        var disposedFromCallback = false;
        notifier.Changed += (_, _) =>
        {
            disposedFromCallback = true;
            notifier.Dispose();
        };

        notifier.Start();
        await WaitUntilAsync(
            () => factory.LastSource is { ArmCount: > 0 },
            "the native source should be armed before emitting");

        factory.LastSource!.Emit();

        await notifier.WorkerCompletion.WaitAsync(WaitTimeout);
        Assert.True(disposedFromCallback);
    }

    [Fact]
    public async Task DisposeTimeoutDoesNotFreeResourcesUnderLiveCallback()
    {
        var factory = new FakeNotificationSourceFactory();
        var notifier = new RegistryProxyChangeNotifier(
            factory.Create,
            RetryDelay,
            TimeSpan.FromMilliseconds(50));
        var callbackStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseCallback = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        notifier.Changed += (_, _) =>
        {
            callbackStarted.TrySetResult(true);
            releaseCallback.Task.GetAwaiter().GetResult();
        };

        notifier.Start();
        await WaitUntilAsync(
            () => factory.LastSource is { ArmCount: > 0 },
            "the native source should be armed before emitting");
        var source = factory.LastSource!;
        source.Emit();
        await callbackStarted.Task.WaitAsync(WaitTimeout);

        notifier.Dispose();

        Assert.False(source.Disposed);
        Assert.False(notifier.WorkerCompletion.IsCompleted);

        releaseCallback.SetResult(true);
        await notifier.WorkerCompletion.WaitAsync(WaitTimeout);
        await WaitUntilAsync(() => source.Disposed, "the worker should release the source after exiting");
    }

    private static async Task WaitUntilAsync(Func<bool> condition, string message)
    {
        var deadline = DateTime.UtcNow + WaitTimeout;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new Xunit.Sdk.XunitException(message);
            }

            await Task.Delay(10);
        }
    }
}
