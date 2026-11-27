using QuickProxy.Core.Proxy;
using QuickProxy.Windows.Proxy;

namespace QuickProxy.Windows.Tests.Proxy;

internal sealed class FakeInternetSettingsRegistry : IInternetSettingsRegistry
{
    private readonly object _sync = new();

    public RegistryEntry ProxyEnableRaw { get; set; } = RegistryEntry.Missing;

    public RegistryEntry ProxyServerRaw { get; set; } = RegistryEntry.Missing;

    public bool? ProxyEnable
    {
        get => ProxyEnableRaw.Exists ? ToBoolean(ProxyEnableRaw) : null;
        set => ProxyEnableRaw = value is { } enabled
            ? RegistryEntry.FromDWord(enabled ? 1 : 0)
            : RegistryEntry.Missing;
    }

    public string? ProxyServer
    {
        get => ProxyServerRaw.Exists ? ToServer(ProxyServerRaw) : null;
        set => ProxyServerRaw = value is null
            ? RegistryEntry.Missing
            : RegistryEntry.FromString(value);
    }

    public string? AutoConfigUrl { get; set; }

    public bool AutoDetect { get; set; }

    public string ProxyOverride { get; set; } = "localhost;127.*;10.*";

    public List<string> Operations { get; } = [];

    public Exception? ReadException { get; set; }

    public Exception? EnabledWriteException { get; set; }

    public Exception? ServerWriteException { get; set; }

    public Exception? DeleteException { get; set; }

    public int ReadCount;

    public RegistryEntry ReadProxyEnable()
    {
        Interlocked.Increment(ref ReadCount);
        if (ReadException is not null)
        {
            throw ReadException;
        }

        lock (_sync)
        {
            return ProxyEnableRaw;
        }
    }

    public RegistryEntry ReadProxyServer()
    {
        Interlocked.Increment(ref ReadCount);
        if (ReadException is not null)
        {
            throw ReadException;
        }

        lock (_sync)
        {
            return ProxyServerRaw;
        }
    }

    public bool ReadHasAutoConfiguration()
    {
        Interlocked.Increment(ref ReadCount);
        if (ReadException is not null)
        {
            throw ReadException;
        }

        lock (_sync)
        {
            return AutoDetect || !string.IsNullOrEmpty(AutoConfigUrl);
        }
    }

    public void WriteProxyEnable(bool enabled)
    {
        if (EnabledWriteException is not null)
        {
            lock (_sync)
            {
                Operations.Add($"write-enabled:{enabled}");
            }

            throw EnabledWriteException;
        }

        lock (_sync)
        {
            Operations.Add($"write-enabled:{enabled}");
            ProxyEnableRaw = RegistryEntry.FromDWord(enabled ? 1 : 0);
        }
    }

    public void WriteProxyServer(string server)
    {
        if (ServerWriteException is not null)
        {
            lock (_sync)
            {
                Operations.Add($"write-server:{server}");
            }

            throw ServerWriteException;
        }

        lock (_sync)
        {
            Operations.Add($"write-server:{server}");
            ProxyServerRaw = RegistryEntry.FromString(server);
        }
    }

    public void WriteProxyEnableRaw(RegistryEntry value)
    {
        if (!value.Exists)
        {
            DeleteProxyEnable();
            return;
        }

        lock (_sync)
        {
            Operations.Add(value.Kind switch
            {
                InternetSettingsValueKind.DWord when value.Value is int dword =>
                    $"write-enabled:{dword != 0}",
                InternetSettingsValueKind.QWord => $"write-enabled-qword:{value.Value}",
                InternetSettingsValueKind.String => $"write-enabled-string:{value.Value}",
                _ => throw new SystemProxyException(
                    "The fake ProxyEnable raw value is not writable."),
            });
            ProxyEnableRaw = value;
        }
    }

    public void WriteProxyServerRaw(RegistryEntry value)
    {
        if (!value.Exists)
        {
            DeleteProxyServer();
            return;
        }

        lock (_sync)
        {
            Operations.Add(value.Kind switch
            {
                InternetSettingsValueKind.String when value.Value is string text =>
                    $"write-server:{text}",
                InternetSettingsValueKind.ExpandString when value.Value is string text =>
                    $"write-server-expand:{text}",
                InternetSettingsValueKind.DWord => $"write-server-dword:{value.Value}",
                InternetSettingsValueKind.QWord => $"write-server-qword:{value.Value}",
                _ => throw new SystemProxyException(
                    "The fake ProxyServer raw value is not writable."),
            });
            ProxyServerRaw = value;
        }
    }

    public void DeleteProxyEnable()
    {
        if (DeleteException is not null)
        {
            throw DeleteException;
        }

        lock (_sync)
        {
            Operations.Add("delete-enabled");
            ProxyEnableRaw = RegistryEntry.Missing;
        }
    }

    public void DeleteProxyServer()
    {
        if (DeleteException is not null)
        {
            throw DeleteException;
        }

        lock (_sync)
        {
            Operations.Add("delete-server");
            ProxyServerRaw = RegistryEntry.Missing;
        }
    }

    private static bool ToBoolean(RegistryEntry entry) =>
        entry.TryGetBoolean(out var value)
            ? value
            : throw new SystemProxyException("The fake ProxyEnable value is not boolean-compatible.");

    private static string ToServer(RegistryEntry entry) =>
        entry.TryGetString(out var value)
            ? value!
            : throw new SystemProxyException("The fake ProxyServer value is not a string.");
}

internal sealed class FakeWinInetNotifier : IWinInetSettingsNotifier
{
    public int NotifyCount { get; private set; }

    public Action? OnNotify { get; set; }

    public Exception? NotifyException { get; set; }

    public void NotifyChanged()
    {
        NotifyCount++;
        OnNotify?.Invoke();
        if (NotifyException is not null)
        {
            throw NotifyException;
        }
    }
}

internal sealed class FakeChangeNotifier : IProxyChangeNotifier
{
    private EventHandler? _changed;
    private Action<Exception>? _failed;

    public event EventHandler? Changed
    {
        add => _changed += value;
        remove => _changed -= value;
    }

    public event Action<Exception>? Failed
    {
        add => _failed += value;
        remove => _failed -= value;
    }

    public int ChangedSubscriberCount => _changed?.GetInvocationList().Length ?? 0;

    public int FailedSubscriberCount => _failed?.GetInvocationList().Length ?? 0;

    public int StartCount { get; private set; }

    public bool Disposed { get; private set; }

    public Exception? StartException { get; set; }

    public void Start()
    {
        StartCount++;
        if (StartException is { } exception)
        {
            StartException = null;
            throw exception;
        }
    }

    public void Emit() => _changed?.Invoke(this, EventArgs.Empty);

    public void Fail(Exception exception) => _failed?.Invoke(exception);

    public void Dispose()
    {
        Disposed = true;
        _changed = null;
        _failed = null;
    }
}

internal sealed class ManualTimerFactory
{
    public List<ManualTimer> Timers { get; } = [];

    public TimeSpan? Interval { get; private set; }

    public Exception? CreateException { get; set; }

    public IDisposable Create(TimeSpan interval, Action callback)
    {
        if (CreateException is { } exception)
        {
            CreateException = null;
            throw exception;
        }

        Interval = interval;
        var timer = new ManualTimer(callback);
        Timers.Add(timer);
        return timer;
    }
}

internal sealed class ManualTimer(Action callback) : IDisposable
{
    public bool Disposed { get; private set; }

    public int FireCount { get; private set; }

    public void Fire()
    {
        if (!Disposed)
        {
            FireCount++;
            callback();
        }
    }

    public void Dispose() => Disposed = true;
}

internal sealed class FakeRegistryNotificationSource : IRegistryNotificationSource
{
    private readonly EventWaitHandle _change = new(false, EventResetMode.AutoReset);
    private int _armCount;

    public WaitHandle ChangeHandle => _change;

    public int ArmCount => Volatile.Read(ref _armCount);

    public bool Disposed { get; private set; }

    public Exception? ArmException { get; set; }

    public void Arm()
    {
        Interlocked.Increment(ref _armCount);
        if (ArmException is { } exception)
        {
            throw exception;
        }
    }

    public void Emit() => _change.Set();

    public void Dispose()
    {
        Disposed = true;
        _change.Dispose();
    }
}

internal sealed class FakeNotificationSourceFactory
{
    private readonly object _sync = new();
    private readonly Queue<Exception> _openFailures = [];
    private readonly List<FakeRegistryNotificationSource> _sources = [];
    private int _openCount;

    public Func<FakeRegistryNotificationSource>? Configure { get; set; }

    public int OpenCount => Volatile.Read(ref _openCount);

    public int SourceCount
    {
        get
        {
            lock (_sync)
            {
                return _sources.Count;
            }
        }
    }

    public FakeRegistryNotificationSource? LastSource
    {
        get
        {
            lock (_sync)
            {
                return _sources.Count == 0 ? null : _sources[^1];
            }
        }
    }

    public void FailNextOpen(Exception exception)
    {
        lock (_sync)
        {
            _openFailures.Enqueue(exception);
        }
    }

    public IRegistryNotificationSource Create()
    {
        Interlocked.Increment(ref _openCount);
        lock (_sync)
        {
            if (_openFailures.Count > 0)
            {
                throw _openFailures.Dequeue();
            }

            var source = Configure?.Invoke() ?? new FakeRegistryNotificationSource();
            _sources.Add(source);
            return source;
        }
    }
}
