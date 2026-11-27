using QuickProxy.Core.Contracts;
using QuickProxy.Windows.Launching;

namespace QuickProxy.Windows.Tests.Launching;

public sealed class WindowsProcessStarterTests
{
    private const string ExpectedUri = "http://127.0.0.1:7890";

    private static string HelperExecutable =>
        Path.Combine(AppContext.BaseDirectory, "QuickProxy.LaunchHelper.exe");

    /// <summary>
    /// Exercises the native CreateProcessW interactive-console path with a real
    /// helper child. Console window visibility/focus cannot be asserted from an
    /// automated test; that remains the Task 5 manual verification item.
    /// </summary>
    [Fact]
    public void InteractiveConsolePathPassesOverridesUnicodeArgumentsAndWorkingDirectory()
    {
        using var directory = new TemporaryDirectory();
        var workingDirectory = Directory.CreateDirectory(
            Path.Combine(directory.Path, "nested", "program directory"));
        var reportPath = Path.Combine(directory.Path, "native 报告.json");
        var arguments =
            $"\"{reportPath}\" \"值 空格\" \"a\\\"b\" \"C:\\Program Files\\工具\" --flag";
        var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["HTTP_PROXY"] = ExpectedUri,
            ["HTTPS_PROXY"] = ExpectedUri,
        };
        var spec = new LaunchSpec(
            HelperExecutable,
            arguments,
            workingDirectory.FullName,
            overrides);

        new WindowsProcessStarter().Start(spec, ProcessLaunchMode.InteractiveConsole);

        var report = HelperReport.Read(reportPath, TimeSpan.FromSeconds(30));
        Assert.Equal(
            ["值 空格", "a\"b", @"C:\Program Files\工具", "--flag"],
            report.Args);
        Assert.Equal(ExpectedUri, report.GetEnvironment("HTTP_PROXY"));
        Assert.Equal(ExpectedUri, report.GetEnvironment("HTTPS_PROXY"));
        Assert.Equal(workingDirectory.FullName, report.CurrentDirectory);
    }
}
