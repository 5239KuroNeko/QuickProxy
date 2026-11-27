using QuickProxy.Core.Configuration;
using QuickProxy.Core.Contracts;
using QuickProxy.Core.Launching;

namespace QuickProxy.Core.Tests.Launching;

public sealed class LaunchSpecFactoryTests
{
    private const string ExpectedUri = "http://127.0.0.1:7890";

    [Fact]
    public void QuotedUnicodeArgumentsAreUnchanged()
    {
        using var directory = new TemporaryDirectory();
        var executable = Path.Combine(directory.Path, "工具 应用.exe");
        File.WriteAllText(executable, string.Empty);
        const string arguments = "--name \"值 空格\" --path \"C:\\Program Files\\工具\" --flag \"a\\\"b\"";
        var entry = new AppEntry(Guid.NewGuid(), "工具", executable, arguments, directory.Path);

        var spec = LaunchSpecFactory.ForApplication(entry, ProxyEndpoint.Parse(ExpectedUri));

        Assert.Equal(executable, spec.FileName);
        Assert.Equal(arguments, spec.Arguments);
        Assert.Equal(directory.Path, spec.WorkingDirectory);
    }

    [Fact]
    public void InjectProxyServerAppendsChromiumFlag()
    {
        using var directory = new TemporaryDirectory();
        var executable = Path.Combine(directory.Path, "app.exe");
        File.WriteAllText(executable, string.Empty);
        var entry = new AppEntry(
            Guid.NewGuid(),
            "App",
            executable,
            "--flag",
            directory.Path,
            injectProxyServer: true);

        var spec = LaunchSpecFactory.ForApplication(entry, ProxyEndpoint.Parse(ExpectedUri));

        Assert.Equal("--flag --proxy-server=127.0.0.1:7890", spec.Arguments);
    }

    [Fact]
    public void InjectProxyServerAloneBecomesOnlyArgument()
    {
        using var directory = new TemporaryDirectory();
        var executable = Path.Combine(directory.Path, "app.exe");
        File.WriteAllText(executable, string.Empty);
        var entry = new AppEntry(
            Guid.NewGuid(),
            "App",
            executable,
            string.Empty,
            directory.Path,
            injectProxyServer: true);

        var spec = LaunchSpecFactory.ForApplication(entry, ProxyEndpoint.Parse(ExpectedUri));

        Assert.Equal("--proxy-server=127.0.0.1:7890", spec.Arguments);
    }

    [Fact]
    public void CmdUsesSystemDirectoryAndDisablesAutoRun()
    {
        var spec = LaunchSpecFactory.ForCmd(ProxyEndpoint.Parse(ExpectedUri));

        Assert.Equal(Path.Combine(Environment.SystemDirectory, "cmd.exe"), spec.FileName);
        Assert.Equal("/d /k", spec.Arguments);
        Assert.True(Directory.Exists(spec.WorkingDirectory));
    }

    [Fact]
    public void OverridesProxyButKeepsUnrelatedEnvironment()
    {
        using var directory = new TemporaryDirectory();
        var executable = Path.Combine(directory.Path, "app.exe");
        File.WriteAllText(executable, string.Empty);
        var entry = new AppEntry(Guid.NewGuid(), "App", executable, string.Empty, directory.Path);

        var spec = LaunchSpecFactory.ForApplication(entry, ProxyEndpoint.Parse(ExpectedUri));

        Assert.Equal(3, spec.EnvironmentOverrides.Count);
        Assert.Equal(ExpectedUri, spec.EnvironmentOverrides["HTTP_PROXY"]);
        Assert.Equal(ExpectedUri, spec.EnvironmentOverrides["HTTPS_PROXY"]);
        Assert.Equal(AppConfig.DefaultNoProxy, spec.EnvironmentOverrides["NO_PROXY"]);
        Assert.DoesNotContain("PATH", spec.EnvironmentOverrides.Keys);
    }

    [Fact]
    public void CustomNoProxyIsUsed()
    {
        using var directory = new TemporaryDirectory();
        var executable = Path.Combine(directory.Path, "app.exe");
        File.WriteAllText(executable, string.Empty);
        var entry = new AppEntry(Guid.NewGuid(), "App", executable, string.Empty, directory.Path);
        var customNoProxy = "localhost,10.0.0.0/8";

        var spec = LaunchSpecFactory.ForApplication(entry, ProxyEndpoint.Parse(ExpectedUri), customNoProxy);

        Assert.Equal(3, spec.EnvironmentOverrides.Count);
        Assert.Equal(customNoProxy, spec.EnvironmentOverrides["NO_PROXY"]);
    }

    [Fact]
    public void DefaultWorkingDirectoryIsProgramDirectory()
    {
        using var directory = new TemporaryDirectory();
        var programDirectory = Directory.CreateDirectory(
            Path.Combine(directory.Path, "distinct", "program directory"));
        var executable = Path.Combine(programDirectory.FullName, "app.exe");
        File.WriteAllText(executable, string.Empty);
        var entry = new AppEntry(Guid.NewGuid(), "App", executable, string.Empty, null);

        var spec = LaunchSpecFactory.ForApplication(entry, ProxyEndpoint.Parse(ExpectedUri));

        Assert.NotEqual(Path.GetFullPath(AppContext.BaseDirectory), spec.WorkingDirectory);
        Assert.Equal(
            Path.GetDirectoryName(Path.GetFullPath(executable)),
            spec.WorkingDirectory);
    }

    [Fact]
    public void RelativeExecutablePathResolvesToFullPathAndUsesItsDirectory()
    {
        var relativeDirectoryName = "quickproxy-relative-" + Guid.NewGuid().ToString("N");
        var relativeRoot = Path.Combine(Environment.CurrentDirectory, relativeDirectoryName);
        var programDirectory = Path.Combine(relativeRoot, "program");
        Directory.CreateDirectory(programDirectory);
        try
        {
            var executable = Path.Combine(programDirectory, "app.exe");
            File.WriteAllText(executable, string.Empty);
            var relativeExecutable = Path.Combine(relativeDirectoryName, "program", "app.exe");
            var entry = new AppEntry(Guid.NewGuid(), "App", relativeExecutable, string.Empty, null);

            var spec = LaunchSpecFactory.ForApplication(entry, ProxyEndpoint.Parse(ExpectedUri));

            Assert.Equal(Path.GetFullPath(executable), spec.FileName);
            Assert.Equal(Path.GetFullPath(programDirectory), spec.WorkingDirectory);
        }
        finally
        {
            Directory.Delete(relativeRoot, recursive: true);
        }
    }

    [Fact]
    public void MissingExecutableIsRejected()
    {
        using var directory = new TemporaryDirectory();
        var entry = new AppEntry(
            Guid.NewGuid(),
            "Missing",
            Path.Combine(directory.Path, "missing.exe"),
            string.Empty,
            directory.Path);

        Assert.Throws<FileNotFoundException>(
            () => LaunchSpecFactory.ForApplication(entry, ProxyEndpoint.Parse(ExpectedUri)));
    }

    [Fact]
    public void NonExecutableIsRejected()
    {
        using var directory = new TemporaryDirectory();
        var script = Path.Combine(directory.Path, "tool.bat");
        File.WriteAllText(script, string.Empty);
        var entry = new AppEntry(Guid.NewGuid(), "Script", script, string.Empty, directory.Path);

        Assert.Throws<ArgumentException>(
            () => LaunchSpecFactory.ForApplication(entry, ProxyEndpoint.Parse(ExpectedUri)));
    }

    [Fact]
    public void MissingWorkingDirectoryIsRejected()
    {
        using var directory = new TemporaryDirectory();
        var executable = Path.Combine(directory.Path, "app.exe");
        File.WriteAllText(executable, string.Empty);
        var entry = new AppEntry(
            Guid.NewGuid(),
            "App",
            executable,
            string.Empty,
            Path.Combine(directory.Path, "missing-directory"));

        Assert.Throws<DirectoryNotFoundException>(
            () => LaunchSpecFactory.ForApplication(entry, ProxyEndpoint.Parse(ExpectedUri)));
    }
}
