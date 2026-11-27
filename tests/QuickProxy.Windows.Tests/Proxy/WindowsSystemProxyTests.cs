using QuickProxy.Core.Proxy;
using QuickProxy.Windows.Proxy;

namespace QuickProxy.Windows.Tests.Proxy;

public sealed class WindowsSystemProxyTests
{
    private const string Desired = "127.0.0.1:7890";

    private static readonly string[] ServerOnlyWrite = ["write-server:new:2"];
    private static readonly string[] EnabledOnlyWrite = ["write-enabled:True"];
    private static readonly string[] ServerThenEnabledWrite =
        ["write-server:new:2", "write-enabled:True"];
    private static readonly string[] DesiredServerThenEnabledWrite =
        [$"write-server:{Desired}", "write-enabled:True"];
    private static readonly string[] VerificationRollbackWrites =
        ["write-server:new:2", "write-enabled:True", "write-enabled:False"];
    private static readonly string[] EnabledThenServerWrite =
        ["write-enabled:True", $"write-server:{Desired}"];

    [Fact]
    public async Task ReadReportsEnabledServerAndAutoConfiguration()
    {
        var registry = new FakeInternetSettingsRegistry
        {
            ProxyEnable = true,
            ProxyServer = Desired,
            AutoConfigUrl = "http://wpad/wpad.dat",
        };
        var notifier = new FakeWinInetNotifier();
        var proxy = new WindowsSystemProxy(registry, notifier);

        var snapshot = await proxy.ReadAsync(CancellationToken.None);

        Assert.Equal(new Core.Contracts.ProxySnapshot(true, Desired, true), snapshot);
        Assert.Equal("localhost;127.*;10.*", registry.ProxyOverride);
        Assert.Empty(registry.Operations);
        Assert.Equal(0, notifier.NotifyCount);
    }

    [Fact]
    public async Task ReadUsesEmptyServerAndFalseEnabledForAbsentValues()
    {
        var proxy = new WindowsSystemProxy(new FakeInternetSettingsRegistry(), new FakeWinInetNotifier());

        var snapshot = await proxy.ReadAsync(CancellationToken.None);

        Assert.Equal(new Core.Contracts.ProxySnapshot(false, string.Empty, false), snapshot);
    }

    [Fact]
    public async Task ReadDetectsAutoDetectFlag()
    {
        var registry = new FakeInternetSettingsRegistry { AutoDetect = true };
        var proxy = new WindowsSystemProxy(registry, new FakeWinInetNotifier());

        var snapshot = await proxy.ReadAsync(CancellationToken.None);

        Assert.True(snapshot.HasAutoConfiguration);
    }

    [Fact]
    public async Task ReadFailureIsWrappedAndPropagates()
    {
        var failure = new IOException("registry unavailable");
        var registry = new FakeInternetSettingsRegistry { ReadException = failure };
        var proxy = new WindowsSystemProxy(registry, new FakeWinInetNotifier());

        var thrown = await Assert.ThrowsAsync<SystemProxyException>(
            () => proxy.ReadAsync(CancellationToken.None));

        Assert.Same(failure, thrown.InnerException);
    }

    [Fact]
    public async Task SetStateWritesServerThenEnabledNotifiesOnceAndVerifies()
    {
        var registry = new FakeInternetSettingsRegistry();
        var notifier = new FakeWinInetNotifier();
        var proxy = new WindowsSystemProxy(registry, notifier);

        await proxy.SetStateAsync(true, Desired, CancellationToken.None);

        Assert.Equal(
            DesiredServerThenEnabledWrite,
            registry.Operations);
        Assert.Equal(1, notifier.NotifyCount);
        var snapshot = await proxy.ReadAsync(CancellationToken.None);
        Assert.Equal(new Core.Contracts.ProxySnapshot(true, Desired, false), snapshot);
        Assert.Null(registry.AutoConfigUrl);
    }

    [Fact]
    public async Task NullFieldsOnlyWriteTheRequestedValue()
    {
        var registry = new FakeInternetSettingsRegistry
        {
            ProxyEnable = true,
            ProxyServer = "old:1",
        };
        var proxy = new WindowsSystemProxy(registry, new FakeWinInetNotifier());

        await proxy.SetStateAsync(null, "new:2", CancellationToken.None);

        Assert.Equal(ServerOnlyWrite, registry.Operations);
        Assert.True(registry.ProxyEnable);
        Assert.Equal("new:2", registry.ProxyServer);
    }

    [Fact]
    public async Task SetEnabledOnlyPreservesServer()
    {
        var registry = new FakeInternetSettingsRegistry
        {
            ProxyEnable = false,
            ProxyServer = "old:1",
        };
        var proxy = new WindowsSystemProxy(registry, new FakeWinInetNotifier());

        await proxy.SetStateAsync(true, null, CancellationToken.None);

        Assert.Equal(EnabledOnlyWrite, registry.Operations);
        Assert.Equal("old:1", registry.ProxyServer);
    }

    [Fact]
    public async Task SetStateWithBothFieldsNullIsANoOp()
    {
        var registry = new FakeInternetSettingsRegistry();
        var notifier = new FakeWinInetNotifier();
        var proxy = new WindowsSystemProxy(registry, notifier);

        await proxy.SetStateAsync(null, null, CancellationToken.None);

        Assert.Empty(registry.Operations);
        Assert.Equal(0, notifier.NotifyCount);
    }

    [Fact]
    public async Task CancellationBeforeWriteDoesNotMutate()
    {
        var registry = new FakeInternetSettingsRegistry();
        var notifier = new FakeWinInetNotifier();
        var proxy = new WindowsSystemProxy(registry, notifier);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => proxy.SetStateAsync(true, Desired, cancellation.Token));

        Assert.Empty(registry.Operations);
        Assert.Equal(0, notifier.NotifyCount);
    }

    [Fact]
    public async Task VerificationFailureRollsBackOnlyFieldsStillMatchingOwnWrite()
    {
        var registry = new FakeInternetSettingsRegistry
        {
            ProxyEnable = false,
            ProxyServer = null,
        };
        var notifier = new FakeWinInetNotifier
        {
            OnNotify = () => registry.ProxyServer = "external:9",
        };
        var proxy = new WindowsSystemProxy(registry, notifier);

        await Assert.ThrowsAsync<SystemProxyException>(
            () => proxy.SetStateAsync(true, "new:2", CancellationToken.None));

        Assert.False(registry.ProxyEnable);
        Assert.Equal("external:9", registry.ProxyServer);
        Assert.Equal(2, notifier.NotifyCount);
        Assert.Equal(
            VerificationRollbackWrites,
            registry.Operations);
    }

    [Fact]
    public async Task RollbackRestoresAbsentValueWithoutRecreatingIt()
    {
        var registry = new FakeInternetSettingsRegistry
        {
            ProxyEnable = null,
            ProxyServer = "old:1",
        };
        var notifier = new FakeWinInetNotifier
        {
            OnNotify = () => registry.ProxyServer = "external:9",
        };
        var proxy = new WindowsSystemProxy(registry, notifier);

        await Assert.ThrowsAsync<SystemProxyException>(
            () => proxy.SetStateAsync(true, "new:2", CancellationToken.None));

        Assert.Null(registry.ProxyEnable);
        Assert.Equal("external:9", registry.ProxyServer);
        Assert.Contains("delete-enabled", registry.Operations);
        Assert.DoesNotContain("delete-server", registry.Operations);
        Assert.Equal(2, notifier.NotifyCount);
    }

    [Fact]
    public async Task RollbackLeavesExternalOverwriteUntouched()
    {
        var registry = new FakeInternetSettingsRegistry
        {
            ProxyEnable = false,
            ProxyServer = "old:1",
        };
        var notifier = new FakeWinInetNotifier
        {
            OnNotify = () =>
            {
                registry.ProxyEnable = false;
                registry.ProxyServer = "external:9";
            },
        };
        var proxy = new WindowsSystemProxy(registry, notifier);

        await Assert.ThrowsAsync<SystemProxyException>(
            () => proxy.SetStateAsync(true, "new:2", CancellationToken.None));

        Assert.False(registry.ProxyEnable);
        Assert.Equal("external:9", registry.ProxyServer);
        Assert.Equal(1, notifier.NotifyCount);
        Assert.Equal(
            ServerThenEnabledWrite,
            registry.Operations);
    }

    [Fact]
    public async Task WriteFailureRollsBackEarlierFieldAndWrapsFailure()
    {
        var failure = new IOException("denied");
        var registry = new FakeInternetSettingsRegistry
        {
            ProxyEnable = null,
            ProxyServer = "old:1",
            EnabledWriteException = failure,
        };
        var notifier = new FakeWinInetNotifier();
        var proxy = new WindowsSystemProxy(registry, notifier);

        var thrown = await Assert.ThrowsAsync<SystemProxyException>(
            () => proxy.SetStateAsync(true, "new:2", CancellationToken.None));

        Assert.Same(failure, thrown.InnerException);
        Assert.Equal("old:1", registry.ProxyServer);
        Assert.Null(registry.ProxyEnable);
        Assert.Equal(1, notifier.NotifyCount);
    }

    [Fact]
    public async Task NotifyFailureRollsBackBothWrittenFields()
    {
        var failure = new InvalidOperationException("wininet not refreshed");
        var registry = new FakeInternetSettingsRegistry
        {
            ProxyEnable = null,
            ProxyServer = "old:1",
        };
        var notifier = new FakeWinInetNotifier { NotifyException = failure };
        var proxy = new WindowsSystemProxy(registry, notifier);

        var thrown = await Assert.ThrowsAsync<SystemProxyException>(
            () => proxy.SetStateAsync(true, "new:2", CancellationToken.None));

        Assert.Same(failure, thrown.InnerException);
        Assert.Equal("old:1", registry.ProxyServer);
        Assert.Null(registry.ProxyEnable);
        Assert.Equal(2, notifier.NotifyCount);
    }

    [Fact]
    public async Task VerificationReadFailurePropagatesWithoutBlindRollback()
    {
        var failure = new IOException("readback failed");
        var registry = new FakeInternetSettingsRegistry
        {
            ProxyEnable = null,
            ProxyServer = null,
        };
        var notifier = new FakeWinInetNotifier
        {
            OnNotify = () => registry.ReadException = failure,
        };
        var proxy = new WindowsSystemProxy(registry, notifier);

        var thrown = await Assert.ThrowsAsync<SystemProxyException>(
            () => proxy.SetStateAsync(true, "new:2", CancellationToken.None));

        Assert.Same(failure, thrown.InnerException);
        Assert.True(registry.ProxyEnable);
        Assert.Equal("new:2", registry.ProxyServer);
        Assert.DoesNotContain("delete-server", registry.Operations);
    }

    [Fact]
    public async Task SetEnabledAndSetServerDelegateToSetState()
    {
        var registry = new FakeInternetSettingsRegistry();
        var proxy = new WindowsSystemProxy(registry, new FakeWinInetNotifier());

        await proxy.SetEnabledAsync(true, CancellationToken.None);
        await proxy.SetServerAsync(Desired, CancellationToken.None);

        Assert.Equal(
            EnabledThenServerWrite,
            registry.Operations);
    }

    [Fact]
    public async Task ReadReportsExpandStringProxyServerWithoutExpansion()
    {
        const string stored = "%USERPROFILE%\\proxy:8080";
        var registry = new FakeInternetSettingsRegistry
        {
            ProxyServerRaw = RegistryEntry.FromExpandString(stored),
        };
        var proxy = new WindowsSystemProxy(registry, new FakeWinInetNotifier());

        var snapshot = await proxy.ReadAsync(CancellationToken.None);

        Assert.Equal(stored, snapshot.Server);
    }

    [Fact]
    public async Task NotifyFailureRestoresPreviousExpandStringProxyServerRepresentation()
    {
        var previous = RegistryEntry.FromExpandString("%USERPROFILE%\\proxy:8080");
        var registry = new FakeInternetSettingsRegistry
        {
            ProxyEnable = false,
            ProxyServerRaw = previous,
        };
        var notifier = new FakeWinInetNotifier
        {
            NotifyException = new InvalidOperationException("wininet not refreshed"),
        };
        var proxy = new WindowsSystemProxy(registry, notifier);

        await Assert.ThrowsAsync<SystemProxyException>(
            () => proxy.SetStateAsync(true, "new:2", CancellationToken.None));

        Assert.Equal(previous, registry.ProxyServerRaw);
    }

    [Theory]
    [InlineData("DWord")]
    [InlineData("QWord")]
    [InlineData("String")]
    public async Task ReadAcceptsSupportedProxyEnableRepresentations(string kindName)
    {
        var kind = Enum.Parse<InternetSettingsValueKind>(kindName);
        var registry = new FakeInternetSettingsRegistry
        {
            ProxyEnableRaw = kind switch
            {
                InternetSettingsValueKind.DWord => RegistryEntry.FromDWord(1),
                InternetSettingsValueKind.QWord => RegistryEntry.FromQWord(1),
                _ => RegistryEntry.FromString("1"),
            },
        };
        var proxy = new WindowsSystemProxy(registry, new FakeWinInetNotifier());

        var snapshot = await proxy.ReadAsync(CancellationToken.None);

        Assert.True(snapshot.Enabled);
    }

    [Theory]
    [InlineData("DWord")]
    [InlineData("QWord")]
    [InlineData("String")]
    public async Task RollbackDoesNotOverwriteExternalProxyEnableRepresentation(string kindName)
    {
        var kind = Enum.Parse<InternetSettingsValueKind>(kindName);
        var external = kind switch
        {
            InternetSettingsValueKind.DWord => RegistryEntry.FromDWord(2),
            InternetSettingsValueKind.QWord => RegistryEntry.FromQWord(1),
            _ => RegistryEntry.FromString("1"),
        };
        var registry = new FakeInternetSettingsRegistry
        {
            ProxyEnable = false,
            ProxyServer = "old:1",
        };
        var notifications = 0;
        var notifier = new FakeWinInetNotifier
        {
            OnNotify = () =>
            {
                // The external edit happens once; rollback's notification must not
                // re-apply it, otherwise it would mask whether rollback overwrote it.
                if (Interlocked.Increment(ref notifications) == 1)
                {
                    registry.ProxyEnableRaw = external;
                    registry.ProxyServer = "external:9";
                }
            },
        };
        var proxy = new WindowsSystemProxy(registry, notifier);

        await Assert.ThrowsAsync<SystemProxyException>(
            () => proxy.SetStateAsync(true, "new:2", CancellationToken.None));

        Assert.Equal(external, registry.ProxyEnableRaw);
        Assert.Equal("external:9", registry.ProxyServer);
    }

    [Theory]
    [InlineData("DWord")]
    [InlineData("QWord")]
    [InlineData("String")]
    public async Task NotifyFailureRestoresPreviousProxyEnableRepresentation(string kindName)
    {
        var kind = Enum.Parse<InternetSettingsValueKind>(kindName);
        var previous = kind switch
        {
            InternetSettingsValueKind.DWord => RegistryEntry.FromDWord(0),
            InternetSettingsValueKind.QWord => RegistryEntry.FromQWord(0),
            _ => RegistryEntry.FromString("0"),
        };
        var registry = new FakeInternetSettingsRegistry
        {
            ProxyEnableRaw = previous,
            ProxyServer = "old:1",
        };
        var notifier = new FakeWinInetNotifier
        {
            NotifyException = new InvalidOperationException("wininet not refreshed"),
        };
        var proxy = new WindowsSystemProxy(registry, notifier);

        await Assert.ThrowsAsync<SystemProxyException>(
            () => proxy.SetStateAsync(true, "new:2", CancellationToken.None));

        Assert.Equal(previous, registry.ProxyEnableRaw);
        Assert.Equal(RegistryEntry.FromString("old:1"), registry.ProxyServerRaw);
        Assert.Equal(2, notifier.NotifyCount);
    }
}
