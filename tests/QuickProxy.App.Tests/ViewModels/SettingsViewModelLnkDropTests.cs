using QuickProxy.App.Properties;
using QuickProxy.App.Services;
using QuickProxy.App.Tests.Fakes;
using QuickProxy.App.ViewModels;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Tests.ViewModels;

/// <summary>
/// Dropping a .lnk should add the target .exe the same way dropping the .exe
/// would — users almost always drag Start Menu / desktop shortcuts.
/// </summary>
public sealed class SettingsViewModelLnkDropTests
{
    [Fact]
    public void DroppingAShortcutAddsTheResolvedExecutable()
    {
        var resolver = new StubShortcutResolver
        {
            Results =
            {
                [@"C:\Users\Example\Desktop\Discord.lnk"] = new ResolvedLaunchTarget(
                    @"C:\Apps\Discord\Discord.exe",
                    "Discord",
                    @"C:\Apps\Discord",
                    "--hidden"),
            },
        };
        var viewModel = Create(resolver);

        var added = viewModel.AddDroppedExecutables([@"C:\Users\Example\Desktop\Discord.lnk"]);

        Assert.Equal(1, added);
        var editor = Assert.Single(viewModel.Applications);
        Assert.Equal(@"C:\Apps\Discord\Discord.exe", editor.ExecutablePath);
        Assert.Equal("Discord", editor.Name);
        Assert.Equal(@"C:\Apps\Discord", editor.WorkingDirectory);
        Assert.Equal("--hidden", editor.Arguments);
        Assert.Null(viewModel.ErrorMessage);
    }

    [Fact]
    public void DroppingABrokenOrNonExeShortcutIsIgnoredLikeOtherUnsupportedFiles()
    {
        var resolver = new StubShortcutResolver(); // resolves nothing
        var viewModel = Create(resolver);

        var added = viewModel.AddDroppedExecutables([@"C:\Users\Example\Desktop\Notes.lnk"]);

        Assert.Equal(0, added);
        Assert.Empty(viewModel.Applications);
        Assert.Equal(Resources.ApplicationsDropIgnored, viewModel.ErrorMessage);
    }

    [Fact]
    public void DroppingAShortcutThatPointsAtAnAlreadyConfiguredExeIsADuplicate()
    {
        var resolver = new StubShortcutResolver
        {
            Results =
            {
                [@"C:\Desktop\Discord.lnk"] = new ResolvedLaunchTarget(
                    @"C:\Apps\Discord\Discord.exe",
                    "Discord",
                    @"C:\Apps\Discord",
                    string.Empty),
            },
        };
        var viewModel = Create(
            resolver,
            [
                new AppEntry(Guid.NewGuid(), "Discord", @"C:\Apps\Discord\Discord.exe", string.Empty, null),
            ]);

        var added = viewModel.AddDroppedExecutables([@"C:\Desktop\Discord.lnk"]);

        Assert.Equal(0, added);
        Assert.Single(viewModel.Applications);
        Assert.Equal(Resources.ApplicationsDropDuplicate, viewModel.ErrorMessage);
    }

    [Fact]
    public void BrowsingAShortcutStoresTheResolvedExecutable()
    {
        var resolver = new StubShortcutResolver
        {
            Results =
            {
                [@"C:\Desktop\Code.lnk"] = new ResolvedLaunchTarget(
                    @"D:\Tools\Code\Code.exe",
                    "Code",
                    @"D:\Tools\Code",
                    string.Empty),
            },
        };
        var picker = new RecordingFilePicker { ExecutableToReturn = @"C:\Desktop\Code.lnk" };
        var viewModel = Create(resolver, filePicker: picker);
        viewModel.AddApplication();

        viewModel.BrowseExecutable();

        var editor = Assert.Single(viewModel.Applications);
        Assert.Equal(@"D:\Tools\Code\Code.exe", editor.ExecutablePath);
        Assert.Equal("Code", editor.Name);
        Assert.Equal(@"D:\Tools\Code", editor.WorkingDirectory);
    }

    private static SettingsViewModel Create(
        IShortcutResolver resolver,
        IEnumerable<AppEntry>? applications = null,
        RecordingFilePicker? filePicker = null) =>
        new(
            new AppConfig(1, AppConfig.Default.ProxyAddress, applications?.ToArray() ?? [], language: "zh-CN"),
            new RecordingConfigStore(),
            static (_, _) => Task.CompletedTask,
            new RecordingNotifier(),
            filePicker ?? new RecordingFilePicker(),
            new RecordingAutoStartService(),
            shortcutResolver: resolver);

    private sealed class StubShortcutResolver : IShortcutResolver
    {
        public Dictionary<string, ResolvedLaunchTarget> Results { get; } =
            new(StringComparer.OrdinalIgnoreCase);

        public bool TryResolve(string path, out ResolvedLaunchTarget target)
        {
            if (Results.TryGetValue(path, out target))
            {
                return true;
            }

            target = default;
            return false;
        }
    }
}
