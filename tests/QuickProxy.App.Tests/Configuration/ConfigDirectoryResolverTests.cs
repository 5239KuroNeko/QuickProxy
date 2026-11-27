using QuickProxy.App.Configuration;

namespace QuickProxy.App.Tests.Configuration;

/// <summary>
/// A packaged (MSIX) install lives under %ProgramFiles%\WindowsApps and is
/// read-only, so the configuration cannot stay next to the executable there.
/// These tests pin down which directory each flavour of the app resolves.
/// </summary>
public sealed class ConfigDirectoryResolverTests
{
    private const string FamilyName = "5239KuroNeko.QuickProxy_v5qn4wfmvgbkr";
    private const string LocalAppData = @"C:\Users\Example\AppData\Local";
    private const string BaseDirectory = @"C:\Program Files\WindowsApps\5239KuroNeko.QuickProxy_1.0.0.0_x64__v5qn4wfmvgbkr";

    [Fact]
    public void PortableBuildKeepsConfigurationNextToTheExecutable()
    {
        var directory = ConfigDirectoryResolver.Resolve(null, LocalAppData, BaseDirectory);

        Assert.Equal(BaseDirectory, directory);
    }

    [Fact]
    public void PackagedBuildUsesThePackageLocalStateDirectory()
    {
        var directory = ConfigDirectoryResolver.Resolve(FamilyName, LocalAppData, BaseDirectory);

        Assert.Equal(
            Path.Combine(LocalAppData, "Packages", FamilyName, "LocalState"),
            directory);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void BlankPackageFamilyNameIsTreatedAsPortable(string familyName)
    {
        var directory = ConfigDirectoryResolver.Resolve(familyName, LocalAppData, BaseDirectory);

        Assert.Equal(BaseDirectory, directory);
    }

    [Fact]
    public void PackagedBuildWithoutLocalApplicationDataFailsLoudly()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => ConfigDirectoryResolver.Resolve(FamilyName, string.Empty, BaseDirectory));

        Assert.Contains("LocalApplicationData", error.Message);
    }

    [Fact]
    public void TestHostHasNoPackageIdentitySoResolutionFallsBackToTheExecutableDirectory()
    {
        Assert.Equal(
            Path.GetFullPath(ConfigDirectoryResolver.PortableHostDirectory()),
            Path.GetFullPath(ConfigDirectoryResolver.Resolve()));
    }

    [Fact]
    public void PortableHostDirectoryPrefersTheProcessExecutableFolder()
    {
        var processPath = Environment.ProcessPath;
        Assert.False(string.IsNullOrWhiteSpace(processPath));

        var expected = Path.GetDirectoryName(Path.GetFullPath(processPath!));
        Assert.Equal(expected, ConfigDirectoryResolver.PortableHostDirectory());
    }

    [Fact]
    public void UnknownPackageIdentityErrorFailsFastInsteadOfAssumingPortable()
    {
        var probe = ConfigDirectoryResolver.CurrentPackageFamilyNameProbe;
        ConfigDirectoryResolver.CurrentPackageFamilyNameProbe = () => throw new InvalidOperationException("GetCurrentPackageFamilyName failed with error 50.");
        try
        {
            var ex = Assert.Throws<InvalidOperationException>(
                () => ConfigDirectoryResolver.Resolve());
            Assert.Contains("GetCurrentPackageFamilyName", ex.Message);
        }
        finally
        {
            ConfigDirectoryResolver.CurrentPackageFamilyNameProbe = probe;
        }
    }
}
