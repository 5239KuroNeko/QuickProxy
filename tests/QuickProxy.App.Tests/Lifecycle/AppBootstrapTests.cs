using QuickProxy.App.Lifecycle;
using QuickProxy.App.Services;
using QuickProxy.App.Tests.Fakes;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Tests.Lifecycle;

public sealed class AppBootstrapTests
{
    [Fact]
    public async Task SecondaryInstanceSignalsPrimaryAndNeverLoadsConfigOrCreatesRuntime()
    {
        var gate = new FakeSingleInstanceGate { IsPrimary = false };
        var store = new RecordingConfigStore();
        var runtimeCreations = 0;
        var bootstrap = Create(gate, store, (_, _, _) =>
        {
            runtimeCreations++;
            return Task.CompletedTask;
        });

        var outcome = await bootstrap.StartAsync(CancellationToken.None);

        Assert.Equal(AppStartupOutcome.Secondary, outcome);
        Assert.True(gate.Signaled);
        Assert.Equal(0, store.LoadCalls);
        Assert.Equal(0, runtimeCreations);
        Assert.Equal(0, gate.ListenerStarts);
    }

    [Fact]
    public async Task PrimaryLoadsConfigurationOnceAndCreatesRuntimeWithIt()
    {
        var gate = new FakeSingleInstanceGate();
        var config = ConfigWith("Saved");
        var store = new RecordingConfigStore { Config = config };
        AppConfig? received = null;
        bool? firstRun = null;
        var bootstrap = Create(gate, store, (loaded, isFirstRun, _) =>
        {
            received = loaded;
            firstRun = isFirstRun;
            return Task.CompletedTask;
        });

        var outcome = await bootstrap.StartAsync(CancellationToken.None);

        Assert.Equal(AppStartupOutcome.Primary, outcome);
        Assert.Same(config, received);
        Assert.False(firstRun);
        Assert.Equal(1, store.LoadCalls);
        Assert.False(gate.Signaled);
    }

    [Fact]
    public async Task CorruptConfigurationRestoreIsExplicitAndNeverSavesDefault()
    {
        var gate = new FakeSingleInstanceGate();
        var store = new RecordingConfigStore
        {
            LoadException = new ConfigurationException(ConfigurationErrorKind.Corrupt, "bad json"),
            RestoreConfig = ConfigWith("Recovered"),
        };
        var recovery = new RecordingRecoveryPrompt();
        recovery.Choices.Enqueue(ConfigurationRecoveryChoice.RestoreBackup);
        AppConfig? received = null;
        var bootstrap = Create(gate, store, recovery, (loaded, _, _) =>
        {
            received = loaded;
            return Task.CompletedTask;
        });

        var outcome = await bootstrap.StartAsync(CancellationToken.None);

        Assert.Equal(AppStartupOutcome.Primary, outcome);
        Assert.Equal(1, store.RestoreCalls);
        Assert.Empty(store.Saves);
        Assert.Equal("Recovered", received!.Applications.Single().Name);
        Assert.Contains("bad json", recovery.Asked.Single().Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CorruptConfigurationResetIsExplicitAndNeverSavesDefault()
    {
        var gate = new FakeSingleInstanceGate();
        var store = new RecordingConfigStore
        {
            LoadException = new ConfigurationException(ConfigurationErrorKind.Corrupt, "bad json"),
            ResetConfig = AppConfig.Default,
        };
        var recovery = new RecordingRecoveryPrompt();
        recovery.Choices.Enqueue(ConfigurationRecoveryChoice.Reset);
        var bootstrap = Create(gate, store, recovery, (_, _, _) => Task.CompletedTask);

        var outcome = await bootstrap.StartAsync(CancellationToken.None);

        Assert.Equal(AppStartupOutcome.Primary, outcome);
        Assert.Equal(1, store.ResetCalls);
        Assert.Empty(store.Saves);
    }

    [Fact]
    public async Task RecoveryCancelExitsWithoutCreatingRuntimeOrTouchingProxy()
    {
        var gate = new FakeSingleInstanceGate();
        var store = new RecordingConfigStore
        {
            LoadException = new ConfigurationException(ConfigurationErrorKind.Corrupt, "bad json"),
        };
        var recovery = new RecordingRecoveryPrompt();
        recovery.Choices.Enqueue(ConfigurationRecoveryChoice.Exit);
        var runtimeCreations = 0;
        var bootstrap = Create(gate, store, recovery, (_, _, _) =>
        {
            runtimeCreations++;
            return Task.CompletedTask;
        });

        var outcome = await bootstrap.StartAsync(CancellationToken.None);

        Assert.Equal(AppStartupOutcome.RecoveryCancelled, outcome);
        Assert.Equal(0, runtimeCreations);
        Assert.Empty(store.Saves);
        Assert.Equal(0, store.RestoreCalls);
        Assert.Equal(0, store.ResetCalls);
    }

    [Fact]
    public async Task RestoreFailurePromptsAgainInsteadOfFallingBackToDefaults()
    {
        var gate = new FakeSingleInstanceGate();
        var store = new RecordingConfigStore
        {
            LoadException = new ConfigurationException(ConfigurationErrorKind.Corrupt, "bad json"),
            RestoreConfig = ConfigWith("Recovered"),
        };
        store.RestoreFailures.Enqueue(new ConfigurationException(
            ConfigurationErrorKind.BackupUnavailable,
            "backup missing"));
        var recovery = new RecordingRecoveryPrompt();
        recovery.Choices.Enqueue(ConfigurationRecoveryChoice.RestoreBackup);
        recovery.Choices.Enqueue(ConfigurationRecoveryChoice.RestoreBackup);
        var bootstrap = Create(gate, store, recovery, (_, _, _) => Task.CompletedTask);

        var outcome = await bootstrap.StartAsync(CancellationToken.None);

        Assert.Equal(AppStartupOutcome.Primary, outcome);
        Assert.Equal(2, recovery.Asked.Count);
        Assert.Contains("backup missing", recovery.Asked[1].Message, StringComparison.Ordinal);
        Assert.Equal(2, store.RestoreCalls);
        Assert.Empty(store.Saves);
    }

    [Fact]
    public async Task MissingConfigurationIsReportedAsFirstRun()
    {
        var gate = new FakeSingleInstanceGate();
        var store = new RecordingConfigStore();
        bool? firstRun = null;
        var bootstrap = Create(
            gate,
            store,
            (_, isFirstRun, _) =>
            {
                firstRun = isFirstRun;
                return Task.CompletedTask;
            },
            configMissingProbe: () => true);

        var outcome = await bootstrap.StartAsync(CancellationToken.None);

        Assert.Equal(AppStartupOutcome.Primary, outcome);
        Assert.True(firstRun);
    }

    [Fact]
    public async Task PresentConfigurationIsNotReportedAsFirstRun()
    {
        var gate = new FakeSingleInstanceGate();
        var store = new RecordingConfigStore();
        bool? firstRun = null;
        var bootstrap = Create(
            gate,
            store,
            (_, isFirstRun, _) =>
            {
                firstRun = isFirstRun;
                return Task.CompletedTask;
            },
            configMissingProbe: () => false);

        var outcome = await bootstrap.StartAsync(CancellationToken.None);

        Assert.Equal(AppStartupOutcome.Primary, outcome);
        Assert.False(firstRun);
    }

    [Fact]
    public async Task RecoveredConfigurationIsNotFirstRunEvenIfTheFileWasMissing()
    {
        var gate = new FakeSingleInstanceGate();
        var store = new RecordingConfigStore
        {
            LoadException = new ConfigurationException(ConfigurationErrorKind.Corrupt, "bad json"),
            RestoreConfig = ConfigWith("Recovered"),
        };
        var recovery = new RecordingRecoveryPrompt();
        recovery.Choices.Enqueue(ConfigurationRecoveryChoice.RestoreBackup);
        bool? firstRun = null;
        var bootstrap = Create(
            gate,
            store,
            recovery,
            (_, isFirstRun, _) =>
            {
                firstRun = isFirstRun;
                return Task.CompletedTask;
            },
            configMissingProbe: () => true);

        var outcome = await bootstrap.StartAsync(CancellationToken.None);

        Assert.Equal(AppStartupOutcome.Primary, outcome);
        Assert.Equal(1, store.RestoreCalls);
        Assert.False(firstRun);
    }

    private static AppBootstrap Create(
        FakeSingleInstanceGate gate,
        RecordingConfigStore store,
        Func<AppConfig, bool, CancellationToken, Task> factory,
        Func<bool>? configMissingProbe = null) =>
        Create(gate, store, new RecordingRecoveryPrompt(), factory, configMissingProbe);

    private static AppBootstrap Create(
        FakeSingleInstanceGate gate,
        RecordingConfigStore store,
        RecordingRecoveryPrompt recovery,
        Func<AppConfig, bool, CancellationToken, Task> factory,
        Func<bool>? configMissingProbe = null) =>
        new(gate, store, recovery, factory, configMissingProbe);

    private static AppConfig ConfigWith(params string[] names) =>
        new(
            1,
            "http://127.0.0.1:7890",
            names.Select(name => new AppEntry(
                Guid.NewGuid(),
                name,
                $"C:\\Apps\\{name}.exe",
                string.Empty,
                null)).ToArray());
}
