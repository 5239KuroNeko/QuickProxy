using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using QuickProxy.Core.Proxy;

namespace QuickProxy.Windows.Proxy;

/// <summary>
/// Watches the current-user Internet Settings key with
/// <c>RegNotifyChangeKeyValue</c> on a dedicated background thread. A missing key
/// or a native notification failure is reported once per failure episode and retried
/// on a bounded interval; the monitor's fallback poll keeps working meanwhile.
/// </summary>
internal sealed class RegistryProxyChangeNotifier : IProxyChangeNotifier
{
    private const int ChangeIndex = 0;
    private const int StopIndex = 1;
    private const int CancellationIndex = 2;

    private readonly Func<IRegistryNotificationSource> _sourceFactory;
    private readonly TimeSpan _retryDelay;
    private readonly TimeSpan _joinTimeout;
    private readonly object _sync = new();

    private Thread? _thread;
    private CancellationTokenSource? _cancellation;
    private EventWaitHandle? _wake;
    private TaskCompletionSource<bool>? _completion;
    private bool _started;
    private bool _disposed;

    public RegistryProxyChangeNotifier()
        : this(
            static () => new Win32RegistryNotificationSource(),
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(2))
    {
    }

    internal RegistryProxyChangeNotifier(
        Func<IRegistryNotificationSource> sourceFactory,
        TimeSpan retryDelay,
        TimeSpan joinTimeout)
    {
        ArgumentNullException.ThrowIfNull(sourceFactory);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(retryDelay, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(joinTimeout, TimeSpan.Zero);

        _sourceFactory = sourceFactory;
        _retryDelay = retryDelay;
        _joinTimeout = joinTimeout;
    }

    public event EventHandler? Changed;

    public event Action<Exception>? Failed;

    /// <summary>
    /// Test/diagnostic completion signal for the watcher thread. The worker also
    /// owns disposal of its wait handle and cancellation source, so this completes
    /// only after those resources are released.
    /// </summary>
    internal Task WorkerCompletion
    {
        get
        {
            lock (_sync)
            {
                return _completion?.Task ?? Task.CompletedTask;
            }
        }
    }

    public void Start()
    {
        lock (_sync)
        {
            if (_started || _disposed)
            {
                return;
            }

            CancellationTokenSource? cancellation = null;
            EventWaitHandle? wake = null;
            try
            {
                cancellation = new CancellationTokenSource();
                wake = new EventWaitHandle(false, EventResetMode.AutoReset);

                // Capture the token before the thread exists: the worker must never
                // evaluate it through a source that Dispose may already have freed.
                var token = cancellation.Token;
                var completion = new TaskCompletionSource<bool>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                var thread = new Thread(() => Watch(wake, cancellation, completion, token))
                {
                    IsBackground = true,
                    Name = "QuickProxy system proxy watcher",
                };

                _cancellation = cancellation;
                _wake = wake;
                _completion = completion;
                _thread = thread;
                _started = true;
                thread.Start();
            }
            catch (Exception)
            {
                _started = false;
                _thread = null;
                _cancellation = null;
                _wake = null;
                _completion = null;
                wake?.Dispose();
                cancellation?.Dispose();
                throw;
            }
        }
    }

    public void Dispose()
    {
        Thread? thread;
        CancellationTokenSource? cancellation;
        EventWaitHandle? wake;
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            thread = _thread;
            cancellation = _cancellation;
            wake = _wake;
        }

        try
        {
            cancellation?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The worker already exited and disposed its own source.
        }

        try
        {
            wake?.Set();
        }
        catch (ObjectDisposedException)
        {
            // The worker already exited and disposed its own wake handle.
        }

        if (thread is null || ReferenceEquals(thread, Thread.CurrentThread))
        {
            // Self-dispose from a Changed callback must not join itself. The worker
            // observes cancellation after the callback returns and frees resources.
            return;
        }

        // The worker owns the wake handle and cancellation source. If it does not
        // acknowledge termination in time, leave those objects to it instead of
        // freeing synchronizers under a live thread.
        _ = thread.Join(_joinTimeout);
    }

    private void Watch(
        EventWaitHandle wake,
        CancellationTokenSource cancellation,
        TaskCompletionSource<bool> completion,
        CancellationToken token)
    {
        var failureReported = false;
        try
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using var source = _sourceFactory() ??
                        throw new IOException(
                            "The current user Internet Settings key is not available.");

                    while (!token.IsCancellationRequested)
                    {
                        source.Arm();
                        failureReported = false;

                        var index = WaitHandle.WaitAny([source.ChangeHandle, wake, token.WaitHandle]);
                        if (index is StopIndex or CancellationIndex)
                        {
                            return;
                        }

                        if (index != ChangeIndex)
                        {
                            throw new IOException(
                                $"Waiting for Internet Settings notifications failed with index {index}.");
                        }

                        RaiseChanged();
                    }
                }
                catch (Exception exception) when (!token.IsCancellationRequested)
                {
                    if (!failureReported)
                    {
                        failureReported = true;
                        RaiseFailed(exception);
                    }

                    if (WaitForRetry(wake, token))
                    {
                        return;
                    }
                }
            }
        }
        catch (Exception)
        {
            // A failed watcher must never crash the app; the fallback poll remains.
        }
        finally
        {
            wake.Dispose();
            cancellation.Dispose();
            completion.TrySetResult(true);
        }
    }

    private bool WaitForRetry(EventWaitHandle wake, CancellationToken token)
    {
        try
        {
            return WaitHandle.WaitAny([wake, token.WaitHandle], _retryDelay) !=
                WaitHandle.WaitTimeout;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }

    private void RaiseChanged()
    {
        try
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception)
        {
            // A subscriber failure must not kill the watcher thread.
        }
    }

    private void RaiseFailed(Exception exception)
    {
        try
        {
            Failed?.Invoke(exception);
        }
        catch (Exception)
        {
            // A subscriber failure must not kill the watcher thread.
        }
    }
}

/// <summary>
/// One native notification channel for the current-user Internet Settings key.
/// Disposing releases both the key and the change event.
/// </summary>
internal interface IRegistryNotificationSource : IDisposable
{
    WaitHandle ChangeHandle { get; }

    void Arm();
}

/// <summary>
/// Win32 implementation of the notification source. Read-only: it never writes a
/// registry value or touches ProxyOverride, WinHTTP or PAC settings.
/// </summary>
internal sealed class Win32RegistryNotificationSource : IRegistryNotificationSource
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
    private const int RegNotifyChangeLastSet = 0x00000004;

    private readonly RegistryKey _key;
    private readonly EventWaitHandle _change;

    public Win32RegistryNotificationSource()
    {
        _key = Registry.CurrentUser.OpenSubKey(KeyPath, writable: false) ??
            throw new IOException("The current user Internet Settings key is not available.");
        try
        {
            _change = new EventWaitHandle(false, EventResetMode.AutoReset);
        }
        catch (Exception)
        {
            _key.Dispose();
            throw;
        }
    }

    public WaitHandle ChangeHandle => _change;

    public void Arm()
    {
        var status = RegNotifyChangeKeyValue(
            _key.Handle,
            false,
            RegNotifyChangeLastSet,
            _change.SafeWaitHandle,
            true);
        if (status != 0)
        {
            throw new SystemProxyException(
                $"Could not register for Internet Settings notifications (Win32 error {status}).");
        }
    }

    public void Dispose()
    {
        _change.Dispose();
        _key.Dispose();
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern int RegNotifyChangeKeyValue(
        SafeRegistryHandle hKey,
        [MarshalAs(UnmanagedType.Bool)] bool watchSubtree,
        int notifyFilter,
        SafeWaitHandle hEvent,
        [MarshalAs(UnmanagedType.Bool)] bool asynchronous);
}
