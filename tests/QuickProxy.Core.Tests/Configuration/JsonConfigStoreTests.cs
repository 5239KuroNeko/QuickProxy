using QuickProxy.Core.Configuration;
using QuickProxy.Core.Contracts;

namespace QuickProxy.Core.Tests.Configuration;

public sealed class JsonConfigStoreTests
{
    [Fact]
    public async Task RoundTripPreservesAppsAndOrder()
    {
        using var directory = new TemporaryDirectory();
        var first = new AppEntry(Guid.NewGuid(), "First tool", @"C:\Tools\first.exe", "--flag \"quoted value\"", @"C:\Tools\first", injectProxyServer: true);
        var second = new AppEntry(Guid.NewGuid(), "Second tool", @"C:\Tools\second.exe", string.Empty, null);
        var third = new AppEntry(Guid.NewGuid(), "Third tool", @"C:\工具\third.exe", "/x", null);
        var config = new AppConfig(1, "http://127.0.0.1:7890", [first, second, third], "localhost,127.0.0.1");

        var store = new JsonConfigStore(directory.Path);
        await store.SaveAsync(config, CancellationToken.None);

        var loaded = await new JsonConfigStore(directory.Path).LoadAsync(CancellationToken.None);

        Assert.Equal(1, loaded.SchemaVersion);
        Assert.Equal("http://127.0.0.1:7890", loaded.ProxyAddress);
        Assert.Equal("localhost,127.0.0.1", loaded.NoProxy);
        Assert.Equal(config.Applications.Select(application => application.Id), loaded.Applications.Select(application => application.Id));
        Assert.Equal(config.Applications.Select(application => application.Name), loaded.Applications.Select(application => application.Name));
        Assert.Equal(first, loaded.Applications[0]);
        Assert.Equal(second, loaded.Applications[1]);
        Assert.Equal(third, loaded.Applications[2]);
        Assert.True(File.Exists(Path.Combine(directory.Path, "quickproxy.json")));
        Assert.False(File.Exists(Path.Combine(directory.Path, "quickproxy.json.tmp")));
        Assert.True(loaded.Applications[0].InjectProxyServer);
        Assert.False(loaded.Applications[1].InjectProxyServer);
    }

    [Fact]
    public async Task MissingInjectProxyServerDefaultsToFalse()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "quickproxy.json");
        var id = Guid.NewGuid();
        await File.WriteAllTextAsync(
            path,
            $$"""
            {"schemaVersion":1,"proxyAddress":"http://127.0.0.1:7890","noProxy":"localhost","applications":[{"id":"{{id}}","name":"Legacy","executablePath":"C:\\Tools\\legacy.exe","arguments":"","workingDirectory":null}]}
            """,
            CancellationToken.None);

        var loaded = await new JsonConfigStore(directory.Path).LoadAsync(CancellationToken.None);

        Assert.False(loaded.Applications[0].InjectProxyServer);
    }

    [Fact]
    public async Task MissingFileReturnsDefaultWithoutWriting()
    {
        using var directory = new TemporaryDirectory();
        var store = new JsonConfigStore(directory.Path);

        var loaded = await store.LoadAsync(CancellationToken.None);

        Assert.Equal(AppConfig.Default.SchemaVersion, loaded.SchemaVersion);
        Assert.Equal(AppConfig.Default.ProxyAddress, loaded.ProxyAddress);
        Assert.Equal(AppConfig.Default.NoProxy, loaded.NoProxy);
        Assert.Empty(loaded.Applications);
        Assert.Empty(Directory.EnumerateFiles(directory.Path));
    }

    [Fact]
    public async Task CorruptAndUnknownVersionNeverReset()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "quickproxy.json");
        var store = new JsonConfigStore(directory.Path);
        const string corruptJson = "{ this is not valid json";
        await File.WriteAllTextAsync(path, corruptJson, CancellationToken.None);

        var corrupt = await Assert.ThrowsAsync<ConfigurationException>(
            () => store.LoadAsync(CancellationToken.None));

        Assert.Equal(ConfigurationErrorKind.Corrupt, corrupt.Kind);
        Assert.Equal(corruptJson, await File.ReadAllTextAsync(path, CancellationToken.None));

        const string unknownVersionJson =
            """{"schemaVersion":2,"proxyAddress":"http://127.0.0.1:7890","applications":[]}""";
        await File.WriteAllTextAsync(path, unknownVersionJson, CancellationToken.None);

        var unsupported = await Assert.ThrowsAsync<ConfigurationException>(
            () => store.LoadAsync(CancellationToken.None));

        Assert.Equal(ConfigurationErrorKind.UnsupportedVersion, unsupported.Kind);
        Assert.Equal(unknownVersionJson, await File.ReadAllTextAsync(path, CancellationToken.None));
        Assert.False(File.Exists(Path.Combine(directory.Path, "quickproxy.json.bak")));
    }

    [Theory]
    [InlineData("""{"proxyAddress":"http://127.0.0.1:7890","applications":[]}""")]
    [InlineData("""{"schemaVersion":1,"applications":[]}""")]
    [InlineData("""{"schemaVersion":1,"proxyAddress":"http://127.0.0.1:7890","applications":null}""")]
    [InlineData("""{"schemaVersion":1,"proxyAddress":"http://127.0.0.1:7890"}""")]
    [InlineData("""{"schemaVersion":1,"proxyAddress":"socks5://127.0.0.1:7890","applications":[]}""")]
    public async Task MissingOrInvalidRequiredDataIsCorrupt(string json)
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "quickproxy.json");
        await File.WriteAllTextAsync(path, json, CancellationToken.None);

        var exception = await Assert.ThrowsAsync<ConfigurationException>(
            () => new JsonConfigStore(directory.Path).LoadAsync(CancellationToken.None));

        Assert.Equal(ConfigurationErrorKind.Corrupt, exception.Kind);
        Assert.Equal(json, await File.ReadAllTextAsync(path, CancellationToken.None));
    }

    [Fact]
    public async Task FailedSavePreservesPreviousFile()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "quickproxy.json");
        var original = new AppConfig(
            1,
            "http://127.0.0.1:7890",
            [new AppEntry(Guid.NewGuid(), "Original", @"C:\Tools\original.exe", string.Empty, null)]);
        await new JsonConfigStore(directory.Path).SaveAsync(original, CancellationToken.None);
        var previousText = await File.ReadAllTextAsync(path, CancellationToken.None);

        var failingStore = new JsonConfigStore(directory.Path, new FailingWriteFileOperations());
        var replacement = new AppConfig(
            1,
            "http://127.0.0.1:7890",
            [new AppEntry(Guid.NewGuid(), "Replacement", @"C:\Tools\replacement.exe", string.Empty, null)]);

        var exception = await Assert.ThrowsAsync<ConfigurationException>(
            () => failingStore.SaveAsync(replacement, CancellationToken.None));

        Assert.Equal(ConfigurationErrorKind.Unwritable, exception.Kind);
        Assert.Equal(previousText, await File.ReadAllTextAsync(path, CancellationToken.None));
        Assert.False(File.Exists(Path.Combine(directory.Path, "quickproxy.json.tmp")));

        var loaded = await new JsonConfigStore(directory.Path).LoadAsync(CancellationToken.None);
        Assert.Equal(original.Applications.Single().Id, loaded.Applications.Single().Id);
    }

    [Fact]
    public async Task RestoreBackupValidatesAndPreservesCorruptOriginal()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "quickproxy.json");
        var backupPath = Path.Combine(directory.Path, "quickproxy.json.bak");
        var store = new JsonConfigStore(directory.Path);
        var original = new AppConfig(
            1,
            "http://127.0.0.1:7890",
            [new AppEntry(Guid.NewGuid(), "Saved", @"C:\Tools\saved.exe", string.Empty, null)]);
        await store.SaveAsync(original, CancellationToken.None);
        await store.SaveAsync(AppConfig.Default, CancellationToken.None);
        Assert.True(File.Exists(backupPath));

        const string corruptText = "{ corrupt now";
        await File.WriteAllTextAsync(path, corruptText, CancellationToken.None);

        var restored = await store.RestoreBackupAsync(CancellationToken.None);

        Assert.Equal(original.Applications.Single().Id, restored.Applications.Single().Id);
        var reloaded = await store.LoadAsync(CancellationToken.None);
        Assert.Equal(original.Applications.Single().Id, reloaded.Applications.Single().Id);
        var preserved = Assert.Single(PreservedOrigins(directory.Path));
        Assert.Equal(corruptText, await File.ReadAllTextAsync(preserved, CancellationToken.None));
    }

    [Fact]
    public async Task RestoreBackupRejectsCorruptBackup()
    {
        using var directory = new TemporaryDirectory();
        var backupPath = Path.Combine(directory.Path, "quickproxy.json.bak");
        await File.WriteAllTextAsync(backupPath, "{ bad backup", CancellationToken.None);
        var store = new JsonConfigStore(directory.Path);

        var exception = await Assert.ThrowsAsync<ConfigurationException>(
            () => store.RestoreBackupAsync(CancellationToken.None));

        Assert.Equal(ConfigurationErrorKind.Corrupt, exception.Kind);
        Assert.Equal("{ bad backup", await File.ReadAllTextAsync(backupPath, CancellationToken.None));
        Assert.False(File.Exists(Path.Combine(directory.Path, "quickproxy.json")));
    }

    [Fact]
    public async Task RestoreBackupWithoutBackupIsUnavailable()
    {
        using var directory = new TemporaryDirectory();
        var store = new JsonConfigStore(directory.Path);

        var exception = await Assert.ThrowsAsync<ConfigurationException>(
            () => store.RestoreBackupAsync(CancellationToken.None));

        Assert.Equal(ConfigurationErrorKind.BackupUnavailable, exception.Kind);
    }

    [Fact]
    public async Task ResetReturnsDefaultAndPreservesOriginal()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "quickproxy.json");
        const string corruptText = "{ broken";
        await File.WriteAllTextAsync(path, corruptText, CancellationToken.None);
        var store = new JsonConfigStore(directory.Path);

        var reset = await store.ResetAsync(CancellationToken.None);

        Assert.Equal(AppConfig.Default.ProxyAddress, reset.ProxyAddress);
        Assert.Empty(reset.Applications);
        var preserved = Assert.Single(PreservedOrigins(directory.Path));
        Assert.Equal(corruptText, await File.ReadAllTextAsync(preserved, CancellationToken.None));
        var loaded = await store.LoadAsync(CancellationToken.None);
        Assert.Equal(AppConfig.Default.ProxyAddress, loaded.ProxyAddress);
        Assert.Empty(loaded.Applications);
    }

    [Fact]
    public async Task TwoSuccessiveResetsKeepBothDistinctOriginals()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "quickproxy.json");
        var store = new JsonConfigStore(directory.Path);
        const string firstText = "{ first original";
        const string secondText = "{ second original";

        await File.WriteAllTextAsync(path, firstText, CancellationToken.None);
        await store.ResetAsync(CancellationToken.None);
        await File.WriteAllTextAsync(path, secondText, CancellationToken.None);
        await store.ResetAsync(CancellationToken.None);

        var preserved = PreservedOrigins(directory.Path);
        Assert.Equal(2, preserved.Length);
        var preservedTexts = new List<string>();
        foreach (var preservedPath in preserved)
        {
            preservedTexts.Add(await File.ReadAllTextAsync(preservedPath, CancellationToken.None));
        }

        Assert.Contains(firstText, preservedTexts);
        Assert.Contains(secondText, preservedTexts);
        var loaded = await store.LoadAsync(CancellationToken.None);
        Assert.Equal(AppConfig.Default.ProxyAddress, loaded.ProxyAddress);
        Assert.Empty(loaded.Applications);
    }

    [Fact]
    public async Task UnreadableConfigurationIsReportedInsteadOfDefault()
    {
        var operations = new ControllableFileOperations
        {
            FileExistsOverride = _ => false,
            BeforeReadAsync = _ => Task.FromException(new UnauthorizedAccessException("Simulated access denial.")),
        };
        var store = new JsonConfigStore(FakeConfigDirectory, operations);

        var exception = await Assert.ThrowsAsync<ConfigurationException>(
            () => store.LoadAsync(CancellationToken.None));

        Assert.Equal(ConfigurationErrorKind.Unreadable, exception.Kind);
    }

    [Fact]
    public async Task UnreadableBackupIsReportedInsteadOfAppearingMissing()
    {
        var backupPath = Path.Combine(FakeConfigDirectory, "quickproxy.json.bak");
        var operations = new ControllableFileOperations
        {
            FileExistsOverride = _ => false,
            BeforeReadAsync = path => string.Equals(path, backupPath, StringComparison.Ordinal)
                ? Task.FromException(new UnauthorizedAccessException("Simulated access denial."))
                : Task.CompletedTask,
        };
        var store = new JsonConfigStore(FakeConfigDirectory, operations);

        var exception = await Assert.ThrowsAsync<ConfigurationException>(
            () => store.RestoreBackupAsync(CancellationToken.None));

        Assert.Equal(ConfigurationErrorKind.Unreadable, exception.Kind);
    }

    [Fact]
    public async Task ResetDoesNotOverwriteWhenCurrentCannotBePreserved()
    {
        var configPath = Path.Combine(FakeConfigDirectory, "quickproxy.json");
        const string originalText = "{ unrecoverable original";
        var operations = new ControllableFileOperations
        {
            FileExistsOverride = _ => false,
            CopyException = new UnauthorizedAccessException("Simulated access denial."),
        };
        operations.Seed(configPath, originalText);
        var store = new JsonConfigStore(FakeConfigDirectory, operations);

        var exception = await Assert.ThrowsAsync<ConfigurationException>(
            () => store.ResetAsync(CancellationToken.None));

        Assert.Equal(ConfigurationErrorKind.Unwritable, exception.Kind);
        Assert.Equal(0, operations.MoveCount);
        Assert.Equal(0, operations.WriteCount);
        Assert.Equal(originalText, operations.Read(configPath));
    }

    [Fact]
    public async Task OverlappingSavesSerializeAndLastSaveWins()
    {
        var operations = new ControllableFileOperations();
        var store = new JsonConfigStore(FakeConfigDirectory, operations);
        await store.SaveAsync(ConfigFor("Initial"), CancellationToken.None);

        var firstWriteStarted = NewSignal();
        var releaseFirstWrite = NewSignal();
        var writes = 0;
        operations.AfterWriteAsync = async _ =>
        {
            if (Interlocked.Increment(ref writes) == 1)
            {
                firstWriteStarted.TrySetResult();
                await releaseFirstWrite.Task.ConfigureAwait(false);
            }
        };

        var firstSave = store.SaveAsync(ConfigFor("First"), CancellationToken.None);
        await firstWriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var writesBeforeFirstSave = operations.WriteCount;
        var secondSave = store.SaveAsync(ConfigFor("Second"), CancellationToken.None);

        await Task.Delay(200);
        Assert.Equal(writesBeforeFirstSave, operations.WriteCount);

        releaseFirstWrite.TrySetResult();
        await Task.WhenAll(firstSave, secondSave);

        var loaded = await store.LoadAsync(CancellationToken.None);
        Assert.Equal("Second", loaded.Applications.Single().Name);
        Assert.False(operations.FileExists(Path.Combine(FakeConfigDirectory, "quickproxy.json.tmp")));
    }

    [Fact]
    public async Task FailedSaveCleanupDoesNotDeleteConcurrentWrite()
    {
        var operations = new ControllableFileOperations();
        var store = new JsonConfigStore(FakeConfigDirectory, operations);
        await store.SaveAsync(ConfigFor("Initial"), CancellationToken.None);

        var firstWriteStarted = NewSignal();
        var releaseFirstWrite = NewSignal();
        var writes = 0;
        operations.AfterWriteAsync = async _ =>
        {
            if (Interlocked.Increment(ref writes) == 1)
            {
                firstWriteStarted.TrySetResult();
                await releaseFirstWrite.Task.ConfigureAwait(false);
                throw new IOException("Simulated write failure.");
            }
        };

        var failingSave = store.SaveAsync(ConfigFor("Failing"), CancellationToken.None);
        await firstWriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var writesBeforeFailingSave = operations.WriteCount;
        var succeedingSave = store.SaveAsync(ConfigFor("Succeeding"), CancellationToken.None);

        await Task.Delay(200);
        Assert.Equal(writesBeforeFailingSave, operations.WriteCount);

        releaseFirstWrite.TrySetResult();
        var exception = await Assert.ThrowsAsync<ConfigurationException>(() => failingSave);

        Assert.Equal(ConfigurationErrorKind.Unwritable, exception.Kind);
        await succeedingSave;
        var loaded = await store.LoadAsync(CancellationToken.None);
        Assert.Equal("Succeeding", loaded.Applications.Single().Name);
        Assert.False(operations.FileExists(Path.Combine(FakeConfigDirectory, "quickproxy.json.tmp")));
    }

    [Fact]
    public async Task RecoverySerializesWithSaveAndReturnsBackup()
    {
        var operations = new ControllableFileOperations();
        var store = new JsonConfigStore(FakeConfigDirectory, operations);
        await store.SaveAsync(ConfigFor("BackupSource"), CancellationToken.None);
        await store.SaveAsync(ConfigFor("Current"), CancellationToken.None);
        var backupPath = Path.Combine(FakeConfigDirectory, "quickproxy.json.bak");

        var backupReadStarted = NewSignal();
        var releaseBackupRead = NewSignal();
        operations.BeforeReadAsync = async path =>
        {
            if (string.Equals(path, backupPath, StringComparison.Ordinal))
            {
                backupReadStarted.TrySetResult();
                await releaseBackupRead.Task.ConfigureAwait(false);
            }
        };

        var writesBeforeRecovery = operations.WriteCount;
        var recovery = store.RestoreBackupAsync(CancellationToken.None);
        await backupReadStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var save = store.SaveAsync(ConfigFor("AfterRecovery"), CancellationToken.None);

        await Task.Delay(200);
        Assert.Equal(writesBeforeRecovery, operations.WriteCount);

        releaseBackupRead.TrySetResult();
        var restored = await recovery;
        await save;
        Assert.Equal("BackupSource", restored.Applications.Single().Name);
        var loaded = await store.LoadAsync(CancellationToken.None);
        Assert.Equal("AfterRecovery", loaded.Applications.Single().Name);
    }

    [Fact]
    public async Task LoadWaitsForPendingSaveAndSeesCommittedDocument()
    {
        var operations = new ControllableFileOperations();
        var store = new JsonConfigStore(FakeConfigDirectory, operations);
        await store.SaveAsync(ConfigFor("Initial"), CancellationToken.None);

        var pendingWriteStarted = NewSignal();
        var releasePendingWrite = NewSignal();
        var writes = 0;
        operations.AfterWriteAsync = async _ =>
        {
            if (Interlocked.Increment(ref writes) == 1)
            {
                pendingWriteStarted.TrySetResult();
                await releasePendingWrite.Task.ConfigureAwait(false);
            }
        };

        var pendingSave = store.SaveAsync(ConfigFor("New"), CancellationToken.None);
        await pendingWriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var load = store.LoadAsync(CancellationToken.None);

        await Task.Delay(200);
        Assert.False(load.IsCompleted);

        releasePendingWrite.TrySetResult();
        await pendingSave;
        var loaded = await load;
        Assert.Equal("New", loaded.Applications.Single().Name);
    }

    private const string FakeConfigDirectory = @"C:\fake-quickproxy";

    private static TaskCompletionSource NewSignal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static AppConfig ConfigFor(string applicationName) =>
        new(
            1,
            "http://127.0.0.1:7890",
            [new AppEntry(Guid.NewGuid(), applicationName, $@"C:\Tools\{applicationName}.exe", string.Empty, null)]);

    private static string[] PreservedOrigins(string directory) =>
        Directory.GetFiles(directory, "quickproxy.json.corrupt.*");

    private sealed class FailingWriteFileOperations : IFileOperations
    {
        public bool FileExists(string path) => File.Exists(path);

        public Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken) =>
            File.ReadAllTextAsync(path, cancellationToken);

        public Task WriteAllTextAsync(string path, string contents, CancellationToken cancellationToken) =>
            throw new IOException("Simulated disk write failure.");

        public void Replace(string sourcePath, string destinationPath, string? backupPath) =>
            File.Replace(sourcePath, destinationPath, backupPath, ignoreMetadataErrors: true);

        public void Move(string sourcePath, string destinationPath) => File.Move(sourcePath, destinationPath);

        public void Copy(string sourcePath, string destinationPath, bool overwrite) =>
            File.Copy(sourcePath, destinationPath, overwrite);

        public void Delete(string path) => File.Delete(path);
    }
}
