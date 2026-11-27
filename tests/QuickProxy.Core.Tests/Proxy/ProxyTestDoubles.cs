using QuickProxy.Core.Configuration;
using QuickProxy.Core.Contracts;
using QuickProxy.Core.Proxy;

namespace QuickProxy.Core.Tests.Proxy;

/// <summary>
/// In-memory system proxy with scriptable reads, writes and read-ordering control.
/// After a successful write it can raise the monitor event, mirroring the WinINet
/// notification produced by the real implementation.
/// </summary>
internal sealed class InMemorySystemProxy : ISystemProxy
{
    private readonly object _sync = new();
    private readonly List<SystemProxyWrite> _writes = [];
    private int _readCount;

    public ProxySnapshot Snapshot { get; set; } = new(false, string.Empty, false);

    public IReadOnlyList<SystemProxyWrite> Writes
    {
        get
        {
            lock (_sync)
            {
                return [.. _writes];
            }
        }
    }

    public int ReadCount => Volatile.Read(ref _readCount);

    public Exception? ReadException { get; set; }

    public Exception? WriteException { get; set; }

    public Func<CancellationToken, Task<ProxySnapshot>>? ReadHandler { get; set; }

    public Action<SystemProxyWrite>? OnWrite { get; set; }

    public Action? AfterWrite { get; set; }

    public Task<ProxySnapshot> ReadAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _readCount);
        if (ReadHandler is not null)
        {
            return ReadHandler(cancellationToken);
        }

        if (ReadException is not null)
        {
            return Task.FromException<ProxySnapshot>(ReadException);
        }

        lock (_sync)
        {
            return Task.FromResult(Snapshot);
        }
    }

    public Task SetEnabledAsync(bool enabled, CancellationToken cancellationToken) =>
        SetStateAsync(enabled, null, cancellationToken);

    public Task SetServerAsync(string server, CancellationToken cancellationToken) =>
        SetStateAsync(null, server, cancellationToken);

    public Task SetStateAsync(bool? enabled, string? server, CancellationToken cancellationToken)
    {
        var write = new SystemProxyWrite(enabled, server);
        lock (_sync)
        {
            _writes.Add(write);
        }

        OnWrite?.Invoke(write);

        if (WriteException is not null)
        {
            return Task.FromException(WriteException);
        }

        lock (_sync)
        {
            Snapshot = new ProxySnapshot(
                enabled ?? Snapshot.Enabled,
                server ?? Snapshot.Server,
                Snapshot.HasAutoConfiguration);
        }

        AfterWrite?.Invoke();
        return Task.CompletedTask;
    }
}

internal sealed record SystemProxyWrite(bool? Enabled, string? Server);

internal sealed class FakeProxyMonitor : IProxyMonitor
{
    public event EventHandler? Changed;

    public int StartCount { get; private set; }

    public bool Disposed { get; private set; }

    public void Start() => StartCount++;

    public void RaiseChanged()
    {
        if (!Disposed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Dispose() => Disposed = true;
}

/// <summary>
/// Prompt double that records every displayed prompt, enforces answer forwarding
/// and tracks the number of simultaneously visible prompts.
/// </summary>
internal sealed class ControllablePrompter : IProxyPrompter
{
    private readonly object _sync = new();
    private readonly List<PromptCall> _calls = [];
    private readonly List<PromptWaiter> _waiters = [];
    private int _active;
    private int _maxActive;

    public Func<ProxyPrompt, CancellationToken, Task<ProxyChoice>>? Handler { get; set; }

    public IReadOnlyList<PromptCall> Calls
    {
        get
        {
            lock (_sync)
            {
                return [.. _calls];
            }
        }
    }

    public int PromptCount
    {
        get
        {
            lock (_sync)
            {
                return _calls.Count;
            }
        }
    }

    public int MaxActive => Volatile.Read(ref _maxActive);

    public int Active => Volatile.Read(ref _active);

    public async Task<ProxyChoice> ConfirmAsync(ProxyPrompt prompt, CancellationToken cancellationToken)
    {
        var call = new PromptCall(prompt, cancellationToken);
        lock (_sync)
        {
            _calls.Add(call);
            var active = Interlocked.Increment(ref _active);
            if (active > Volatile.Read(ref _maxActive))
            {
                Volatile.Write(ref _maxActive, active);
            }

            for (var index = _waiters.Count - 1; index >= 0; index--)
            {
                if (_waiters[index].Minimum <= _calls.Count)
                {
                    var waiter = _waiters[index];
                    _waiters.RemoveAt(index);
                    waiter.Completion.TrySetResult(call);
                }
            }
        }

        try
        {
            if (Handler is not null)
            {
                return await Handler(prompt, cancellationToken).ConfigureAwait(false);
            }

            return await call.Result.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Decrement(ref _active);
        }
    }

    public Task<PromptCall> WaitForCallAsync(int number)
    {
        lock (_sync)
        {
            if (_calls.Count >= number)
            {
                return Task.FromResult(_calls[number - 1]);
            }

            var waiter = new PromptWaiter(number);
            _waiters.Add(waiter);
            return waiter.Completion.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

    public void Answer(int number, ProxyChoice choice)
    {
        PromptCall call;
        lock (_sync)
        {
            call = _calls[number - 1];
        }

        call.Result.TrySetResult(choice);
    }

    private sealed class PromptWaiter(int minimum)
    {
        public int Minimum { get; } = minimum;

        public TaskCompletionSource<PromptCall> Completion { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}

internal sealed class PromptCall(ProxyPrompt prompt, CancellationToken token)
{
    public ProxyPrompt Prompt { get; } = prompt;

    public CancellationToken Token { get; } = token;

    public TaskCompletionSource<ProxyChoice> Result { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}

internal sealed class ProxyCoordinatorHarness : IDisposable
{
    private readonly object _eventsSync = new();
    private readonly List<string> _events = [];
    private readonly List<Exception> _operationFailures = [];

    public ProxyCoordinatorHarness()
    {
        System.AfterWrite = Monitor.RaiseChanged;
        Coordinator = new ProxyCoordinator(System, Monitor, Prompter);
        Coordinator.SnapshotChanged += snapshot =>
        {
            lock (_eventsSync)
            {
                _events.Add($"snapshot:{snapshot.Enabled}:{snapshot.Server}");
            }
        };
        Coordinator.ReadFailed += exception =>
        {
            lock (_eventsSync)
            {
                _events.Add($"failed:{exception.GetType().Name}:{exception.Message}");
            }
        };
        Coordinator.OperationFailed += exception =>
        {
            lock (_eventsSync)
            {
                _operationFailures.Add(exception);
            }
        };
    }

    public InMemorySystemProxy System { get; } = new();

    public FakeProxyMonitor Monitor { get; } = new();

    public ControllablePrompter Prompter { get; } = new();

    public ProxyCoordinator Coordinator { get; }

    public ProxyEndpoint Endpoint { get; } = ProxyEndpoint.Parse("http://127.0.0.1:7890");

    public ProxyEndpoint AlternateEndpoint { get; } = ProxyEndpoint.Parse("http://127.0.0.1:9090");

    public string DesiredServer => Endpoint.ServerAddress;

    public IReadOnlyList<string> Events
    {
        get
        {
            lock (_eventsSync)
            {
                return [.. _events];
            }
        }
    }

    public IReadOnlyList<Exception> OperationFailures
    {
        get
        {
            lock (_eventsSync)
            {
                return [.. _operationFailures];
            }
        }
    }

    /// <summary>
    /// Waits for the refresh tasks the coordinator scheduled from monitor
    /// notifications. Only call when no prompt is expected to be waiting.
    /// </summary>
    public async Task DrainMonitorRefreshAsync()
    {
        while (true)
        {
            var task = Coordinator.PendingMonitorRefresh;
            if (task is null)
            {
                return;
            }

            await task.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            if (ReferenceEquals(task, Coordinator.PendingMonitorRefresh))
            {
                return;
            }
        }
    }

    public void Dispose() => Coordinator.Dispose();
}
