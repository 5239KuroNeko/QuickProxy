using QuickProxy.Core.Configuration;
using QuickProxy.Core.Contracts;
using QuickProxy.Core.Launching;
using QuickProxy.Windows.Launching;

namespace QuickProxy.Windows.Tests.Launching;

public sealed class WindowsProcessLauncherTests
{
    private const string ExpectedUri = "http://127.0.0.1:7890";

    private static string HelperExecutable =>
        Path.Combine(AppContext.BaseDirectory, "QuickProxy.LaunchHelper.exe");

    [Fact]
    public void LaunchInheritsEnvironmentAndOverridesProxyCaseInsensitively()
    {
        using var directory = new TemporaryDirectory();
        var reportPath = Path.Combine(directory.Path, "environment-report.json");
        var markerName = "QUICKPROXY_TASK2_INHERITED_" + Guid.NewGuid().ToString("N");
        const string markerValue = "继承的值";
        var previousLowerHttp = Environment.GetEnvironmentVariable("http_proxy");
        var previousLowerHttps = Environment.GetEnvironmentVariable("https_proxy");
        try
        {
            Environment.SetEnvironmentVariable(markerName, markerValue, EnvironmentVariableTarget.Process);
            Environment.SetEnvironmentVariable(
                "http_proxy",
                "http://127.0.0.1:9",
                EnvironmentVariableTarget.Process);
            Environment.SetEnvironmentVariable(
                "https_proxy",
                "http://127.0.0.1:9",
                EnvironmentVariableTarget.Process);

            var entry = new AppEntry(
                Guid.NewGuid(),
                "Launch helper",
                HelperExecutable,
                $"\"{reportPath}\"",
                directory.Path);
            var spec = LaunchSpecFactory.ForApplication(entry, ProxyEndpoint.Parse(ExpectedUri));

            new WindowsProcessLauncher().Start(spec);

            var report = HelperReport.Read(reportPath, TimeSpan.FromSeconds(30));
            Assert.Equal(ExpectedUri, report.GetEnvironment("HTTP_PROXY"));
            Assert.Equal(ExpectedUri, report.GetEnvironment("HTTPS_PROXY"));
            Assert.Equal(ExpectedUri, report.GetEnvironment("http_proxy"));
            Assert.Equal(ExpectedUri, report.GetEnvironment("https_proxy"));
            Assert.Equal(markerValue, report.GetEnvironment(markerName));
        }
        finally
        {
            Environment.SetEnvironmentVariable(markerName, null, EnvironmentVariableTarget.Process);
            Environment.SetEnvironmentVariable("http_proxy", previousLowerHttp, EnvironmentVariableTarget.Process);
            Environment.SetEnvironmentVariable("https_proxy", previousLowerHttps, EnvironmentVariableTarget.Process);
        }
    }

    [Fact]
    public void RawQuotedUnicodeArgumentsReachChildUnchanged()
    {
        using var directory = new TemporaryDirectory();
        var reportPath = Path.Combine(directory.Path, "参数 报告.json");
        var arguments =
            $"\"{reportPath}\" \"值 空格\" \"a\\\"b\" \"C:\\Program Files\\工具\" --flag";
        var entry = new AppEntry(Guid.NewGuid(), "Launch helper", HelperExecutable, arguments, directory.Path);
        var spec = LaunchSpecFactory.ForApplication(entry, ProxyEndpoint.Parse(ExpectedUri));

        new WindowsProcessLauncher().Start(spec);

        var report = HelperReport.Read(reportPath, TimeSpan.FromSeconds(30));
        Assert.Equal(
            ["值 空格", "a\"b", @"C:\Program Files\工具", "--flag"],
            report.Args);
    }

    [Fact]
    public void CmdSpecUsesInteractiveConsoleLaunchMode()
    {
        var starter = new RecordingProcessStarter();
        var launcher = new WindowsProcessLauncher(starter);

        launcher.Start(LaunchSpecFactory.ForCmd(ProxyEndpoint.Parse(ExpectedUri)));

        Assert.Equal(ProcessLaunchMode.InteractiveConsole, Assert.Single(starter.Requests).Mode);
    }

    [Fact]
    public void ApplicationSpecUsesApplicationLaunchMode()
    {
        using var directory = new TemporaryDirectory();
        var executable = Path.Combine(directory.Path, "app.exe");
        File.WriteAllText(executable, string.Empty);
        var entry = new AppEntry(Guid.NewGuid(), "App", executable, string.Empty, directory.Path);
        var starter = new RecordingProcessStarter();
        var launcher = new WindowsProcessLauncher(starter);

        launcher.Start(LaunchSpecFactory.ForApplication(entry, ProxyEndpoint.Parse(ExpectedUri)));

        Assert.Equal(ProcessLaunchMode.Application, Assert.Single(starter.Requests).Mode);
    }

    [Fact]
    public void NullSpecIsRejected()
    {
        var launcher = new WindowsProcessLauncher();

        Assert.Throws<ArgumentNullException>(() => launcher.Start(null!));
    }

    [Fact]
    public void EnvironmentBlockOverridesProxyAndKeepsUnrelatedValues()
    {
        var inherited = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["PATH"] = @"C:\Windows",
            ["http_proxy"] = "http://127.0.0.1:9",
        };
        var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["HTTP_PROXY"] = ExpectedUri,
            ["HTTPS_PROXY"] = ExpectedUri,
        };

        var merged = ProcessEnvironment.Merge(inherited, overrides);
        var block = ProcessEnvironment.ToBlock(merged);
        var entries = block.Split('\0', StringSplitOptions.RemoveEmptyEntries);

        Assert.Contains("PATH=C:\\Windows", entries, StringComparer.Ordinal);
        Assert.Contains(
            entries,
            entry => string.Equals(entry, $"HTTP_PROXY={ExpectedUri}", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(
            entries,
            entry => string.Equals(entry, $"HTTPS_PROXY={ExpectedUri}", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(
            entries,
            entry => entry.Contains("127.0.0.1:9", StringComparison.Ordinal));
        Assert.EndsWith("\0\0", block, StringComparison.Ordinal);
    }
}
