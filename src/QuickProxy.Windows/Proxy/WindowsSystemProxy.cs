using QuickProxy.Core.Contracts;
using QuickProxy.Core.Proxy;

namespace QuickProxy.Windows.Proxy;

/// <summary>
/// Manages the current user's manual system proxy (ProxyEnable, ProxyServer),
/// notifies WinINet once per logical update and verifies the readback. Rollback
/// compares the exact raw registry representation this tool wrote, so an external
/// update (including the same boolean value stored as QWORD or string) is never
/// overwritten, and restores the previous representation (or absence) faithfully.
/// </summary>
public sealed class WindowsSystemProxy : ISystemProxy
{
    private readonly IInternetSettingsRegistry _registry;
    private readonly IWinInetSettingsNotifier _notifier;

    public WindowsSystemProxy()
        : this(new RegistryInternetSettingsRegistry(), new WinInetSettingsNotifier())
    {
    }

    internal WindowsSystemProxy(
        IInternetSettingsRegistry registry,
        IWinInetSettingsNotifier notifier)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(notifier);

        _registry = registry;
        _notifier = notifier;
    }

    public Task<ProxySnapshot> ReadAsync(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<ProxySnapshot>(cancellationToken);
        }

        try
        {
            var enabledEntry = _registry.ReadProxyEnable();
            var enabled = false;
            if (enabledEntry.Exists && !enabledEntry.TryGetBoolean(out enabled))
            {
                throw new SystemProxyException("'ProxyEnable' has an unsupported registry value type.");
            }

            var serverEntry = _registry.ReadProxyServer();
            string server;
            if (!serverEntry.Exists)
            {
                server = string.Empty;
            }
            else if (serverEntry.TryGetString(out var text))
            {
                server = text!;
            }
            else
            {
                throw new SystemProxyException("'ProxyServer' has an unsupported registry value type.");
            }

            var hasAutoConfiguration = _registry.ReadHasAutoConfiguration();
            return Task.FromResult(new ProxySnapshot(enabled, server, hasAutoConfiguration));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Task.FromException<ProxySnapshot>(new SystemProxyException(
                "Could not read the current user system proxy settings.",
                exception));
        }
    }

    public Task SetEnabledAsync(bool enabled, CancellationToken cancellationToken) =>
        SetStateAsync(enabled, null, cancellationToken);

    public Task SetServerAsync(string server, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(server);
        return SetStateAsync(null, server, cancellationToken);
    }

    public Task SetStateAsync(bool? enabled, string? server, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled(cancellationToken);
        }

        if (enabled is null && server is null)
        {
            return Task.CompletedTask;
        }

        try
        {
            WriteState(enabled, server, cancellationToken);
            return Task.CompletedTask;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled(cancellationToken);
        }
        catch (Exception exception)
        {
            return Task.FromException(exception as SystemProxyException ?? new SystemProxyException(
                "Could not update the current user system proxy settings.",
                exception));
        }
    }

    private void WriteState(bool? enabled, string? server, CancellationToken cancellationToken)
    {
        var previousEnabled = _registry.ReadProxyEnable();
        var previousServer = _registry.ReadProxyServer();
        cancellationToken.ThrowIfCancellationRequested();

        var attemptedEnabled = enabled is { } enabledValue
            ? RegistryEntry.FromDWord(enabledValue ? 1 : 0)
            : (RegistryEntry?)null;
        var attemptedServer = server is null
            ? (RegistryEntry?)null
            : RegistryEntry.FromString(server);

        var serverWritten = false;
        var enabledWritten = false;
        try
        {
            // Address first, then the enable flag: the user-visible state flips once
            // and a single WinINet notification follows the logical update.
            if (server is not null)
            {
                _registry.WriteProxyServer(server);
                serverWritten = true;
            }

            if (enabled is not null)
            {
                _registry.WriteProxyEnable(enabled.Value);
                enabledWritten = true;
            }

            cancellationToken.ThrowIfCancellationRequested();
            _notifier.NotifyChanged();
        }
        catch (Exception)
        {
            RollBack(
                previousEnabled,
                previousServer,
                attemptedEnabled,
                attemptedServer,
                enabledWritten,
                serverWritten);
            throw;
        }

        try
        {
            var actualEnabled = _registry.ReadProxyEnable();
            var actualServer = _registry.ReadProxyServer();
            var expectedEnabled = attemptedEnabled ?? previousEnabled;
            var expectedServer = attemptedServer ?? previousServer;

            // Raw comparison: an external same-value value of another kind is not
            // this tool's write and must fail verification without being rolled back.
            if (actualEnabled != expectedEnabled || actualServer != expectedServer)
            {
                RollBack(
                    previousEnabled,
                    previousServer,
                    attemptedEnabled,
                    attemptedServer,
                    enabledWritten,
                    serverWritten);
                throw new SystemProxyException(
                    "The system proxy could not be verified after the write.");
            }
        }
        catch (SystemProxyException)
        {
            throw;
        }
        catch (Exception exception)
        {
            // Without a successful readback we cannot prove that a field still holds
            // our value; rolling back would risk overwriting an external update.
            throw new SystemProxyException(
                "The system proxy could not be verified after the write.",
                exception);
        }
    }

    private void RollBack(
        RegistryEntry previousEnabled,
        RegistryEntry previousServer,
        RegistryEntry? attemptedEnabled,
        RegistryEntry? attemptedServer,
        bool enabledWritten,
        bool serverWritten)
    {
        var restored = false;
        try
        {
            if (enabledWritten && attemptedEnabled is { } enabled)
            {
                restored |= TryRestoreEnabled(previousEnabled, enabled);
            }

            if (serverWritten && attemptedServer is { } server)
            {
                restored |= TryRestoreServer(previousServer, server);
            }
        }
        catch (Exception)
        {
            // Best effort rollback; the original failure is reported by the caller.
            return;
        }

        if (!restored)
        {
            return;
        }

        try
        {
            _notifier.NotifyChanged();
        }
        catch (Exception)
        {
            // Verification failure remains the reported error.
        }
    }

    private bool TryRestoreEnabled(RegistryEntry previous, RegistryEntry attempted)
    {
        RegistryEntry current;
        try
        {
            current = _registry.ReadProxyEnable();
        }
        catch (Exception)
        {
            return false;
        }

        // Exact raw comparison: another kind or value, including the same boolean
        // stored as QWORD/string, belongs to an external update and is left alone.
        if (current != attempted)
        {
            return false;
        }

        if (previous.Exists)
        {
            _registry.WriteProxyEnableRaw(previous);
        }
        else
        {
            _registry.DeleteProxyEnable();
        }

        return true;
    }

    private bool TryRestoreServer(RegistryEntry previous, RegistryEntry attempted)
    {
        RegistryEntry current;
        try
        {
            current = _registry.ReadProxyServer();
        }
        catch (Exception)
        {
            return false;
        }

        if (current != attempted)
        {
            return false;
        }

        if (previous.Exists)
        {
            _registry.WriteProxyServerRaw(previous);
        }
        else
        {
            _registry.DeleteProxyServer();
        }

        return true;
    }
}
