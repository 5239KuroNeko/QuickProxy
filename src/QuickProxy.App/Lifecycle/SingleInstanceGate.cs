using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace QuickProxy.App.Lifecycle;

/// <summary>
/// Current-user (session-scoped) named mutex plus an auto-reset activation event.
/// The mutex is acquired and released on the same thread; the activation listener
/// is a cancellable background wait so a second launch can open settings without
/// constructing a second proxy coordinator or tray icon. The listener thread owns
/// the synchronization objects it waits on and releases them when it exits, so a
/// bounded join expiring can never free a wait under a live worker.
/// </summary>
public sealed class SingleInstanceGate : ISingleInstanceGate
{
    private static readonly TimeSpan DefaultListenerJoinTimeout = TimeSpan.FromSeconds(2);

    private readonly string _mutexName;
    private readonly string _activationEventName;
    private readonly TimeSpan _listenerJoinTimeout;

    private Mutex? _mutex;
    private EventWaitHandle? _activation;
    private Thread? _listener;
    private CancellationTokenSource? _listenerStop;
    private TaskCompletionSource<bool>? _listenerCompletion;
    private CancellationToken _listenerToken;
    private int _ownerThreadId;
    private bool _owned;
    private bool _acquireAttempted;
    private bool _listenerStarted;
    private bool _disposed;

    public SingleInstanceGate()
        : this(CurrentUserScope())
    {
    }

    internal SingleInstanceGate(string userScope)
        : this(userScope, DefaultListenerJoinTimeout)
    {
    }

    internal SingleInstanceGate(string userScope, TimeSpan listenerJoinTimeout)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userScope);
        ArgumentOutOfRangeException.ThrowIfLessThan(listenerJoinTimeout, TimeSpan.Zero);

        _listenerJoinTimeout = listenerJoinTimeout;

        var suffix = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(userScope)))[..16];
        _mutexName = $"Local\\QuickProxy.{suffix}.Mutex";
        _activationEventName = $"Local\\QuickProxy.{suffix}.Activate";
    }

    /// <summary>
    /// Test seam for the activation wait. Production waits with
    /// <see cref="WaitHandle.WaitAny(WaitHandle[])"/>; a test can hold the worker
    /// inside the wait to prove that disposal never frees synchronization objects
    /// still owned by the listener.
    /// </summary>
    internal Func<WaitHandle[], int> WaitForSignal { get; set; } = WaitHandle.WaitAny;

    /// <summary>
    /// Test/diagnostic completion signal for the listener thread. It completes
    /// only after the worker released the synchronization objects it owned.
    /// </summary>
    internal Task WorkerCompletion => _listenerCompletion?.Task ?? Task.CompletedTask;

    /// <summary>Token owned by the listener thread once it starts.</summary>
    internal CancellationToken WorkerToken => _listenerToken;

    public bool TryAcquirePrimary()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_acquireAttempted)
        {
            throw new InvalidOperationException("Primary acquisition may only be attempted once.");
        }

        _acquireAttempted = true;
        _ownerThreadId = Environment.CurrentManagedThreadId;

        // Create the activation event before the mutex so a secondary instance
        // cannot observe a primary mutex without an event to signal.
        _activation = new EventWaitHandle(
            initialState: false,
            EventResetMode.AutoReset,
            _activationEventName);
        try
        {
            _mutex = new Mutex(initiallyOwned: false, _mutexName);
        }
        catch (Exception)
        {
            _activation.Dispose();
            _activation = null;
            throw;
        }

        try
        {
            _owned = _mutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            // The previous process died without releasing; ownership is ours.
            _owned = true;
        }

        return _owned;
    }

    public void SignalActivation()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_activation is not null)
        {
            try
            {
                _activation.Set();
            }
            catch (ObjectDisposedException)
            {
                // The listener already stopped and released its snapshot.
            }

            return;
        }

        if (EventWaitHandle.TryOpenExisting(_activationEventName, out var existing))
        {
            using (existing)
            {
                existing.Set();
            }
        }
    }

    public void StartActivationListener(Action onActivated, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(onActivated);
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_owned || _activation is null)
        {
            throw new InvalidOperationException("Activation listener requires primary ownership.");
        }

        if (_listener is not null)
        {
            throw new InvalidOperationException("Activation listener has already been started.");
        }

        var listenerStop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var stopToken = listenerStop.Token;
        var activation = _activation;
        var completion = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        // Snapshot the handles/token before the thread exists: the worker must never
        // resolve them through fields that Dispose may have replaced or freed.
        _listenerStop = listenerStop;
        _listenerToken = stopToken;
        _listenerCompletion = completion;
        var listener = new Thread(() => Listen(activation, listenerStop, completion, onActivated, stopToken))
        {
            IsBackground = true,
            Name = "QuickProxy activation listener",
        };

        try
        {
            listener.Start();
        }
        catch (Exception)
        {
            _listener = null;
            _listenerStop = null;
            _listenerCompletion = null;
            _listenerToken = default;
            listenerStop.Dispose();
            throw;
        }

        _listener = listener;
        _listenerStarted = true;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        var listener = _listener;
        var listenerStop = _listenerStop;

        try
        {
            listenerStop?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The worker already exited and disposed its own source.
        }

        if (listener is not null && !ReferenceEquals(listener, Thread.CurrentThread))
        {
            // Bounded probe only: if the worker is still inside the wait or a user
            // callback, leave its handles and cancellation source to it. It owns
            // them and frees them as its last action.
            _ = listener.Join(_listenerJoinTimeout);
        }

        if (_owned)
        {
            // Mutex ownership is thread-affine. Normal exit runs on the WPF UI
            // thread that acquired it; from another thread, leaving it unreleased
            // is safer than releasing it from the wrong thread.
            if (Environment.CurrentManagedThreadId == _ownerThreadId)
            {
                try
                {
                    _mutex?.ReleaseMutex();
                }
                catch (ApplicationException exception)
                {
                    Debug.WriteLine($"QuickProxy could not release the instance mutex: {exception}");
                }
            }

            _owned = false;
        }

        if (!_listenerStarted)
        {
            // No worker exists to own the activation event; the gate still does.
            _activation?.Dispose();
        }

        _mutex?.Dispose();
    }

    private void Listen(
        EventWaitHandle activation,
        CancellationTokenSource listenerStop,
        TaskCompletionSource<bool> completion,
        Action onActivated,
        CancellationToken stopToken)
    {
        try
        {
            while (!stopToken.IsCancellationRequested)
            {
                var index = WaitForSignal([activation, stopToken.WaitHandle]);
                if (index != 0)
                {
                    return;
                }

                try
                {
                    onActivated();
                }
                catch (Exception exception)
                {
                    Debug.WriteLine($"QuickProxy activation callback failed: {exception}");
                }
            }
        }
        catch (Exception exception)
        {
            // A listener failure must never crash the process; the primary keeps
            // running and only loses the "open settings" convenience.
            Debug.WriteLine($"QuickProxy activation listener failed: {exception}");
        }
        finally
        {
            // The worker owns the objects it waits on. Dispose may have returned
            // after a bounded join without waiting for us, so nobody else may free
            // these while this thread is still alive.
            activation.Dispose();
            listenerStop.Dispose();
            completion.TrySetResult(true);
        }
    }

    private static string CurrentUserScope()
    {
        var domain = Environment.UserDomainName;
        var user = Environment.UserName;
        return $"{domain}\\{user}";
    }
}
