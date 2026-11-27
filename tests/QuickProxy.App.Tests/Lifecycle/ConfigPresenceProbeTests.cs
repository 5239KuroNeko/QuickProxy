using QuickProxy.App.Lifecycle;

namespace QuickProxy.App.Tests.Lifecycle;

public sealed class ConfigPresenceProbeTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), $"quickproxy-presence-{Guid.NewGuid():N}");

    public ConfigPresenceProbeTests() => Directory.CreateDirectory(_directory);

    [Fact]
    public void MissingConfigFileIsFirstRun() =>
        Assert.True(ConfigPresenceProbe.IsConfigMissing(_directory));

    [Fact]
    public void ExistingConfigFileIsNotFirstRun()
    {
        File.WriteAllText(Path.Combine(_directory, "quickproxy.json"), "{}");

        Assert.False(ConfigPresenceProbe.IsConfigMissing(_directory));
    }

    [Fact]
    public void MissingDirectoryIsFirstRun()
    {
        var missing = Path.Combine(_directory, "not-created");

        Assert.True(ConfigPresenceProbe.IsConfigMissing(missing));
    }

    [Fact]
    public void DirectoryNamedLikeTheConfigIsPresentNotMissing()
    {
        // File.Exists would report false here; the probe must not confuse a
        // present-but-not-a-file entry with absence.
        Directory.CreateDirectory(Path.Combine(_directory, "quickproxy.json"));

        Assert.False(ConfigPresenceProbe.IsConfigMissing(_directory));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // Best-effort test cleanup.
        }
    }
}
