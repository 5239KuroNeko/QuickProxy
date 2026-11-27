using QuickProxy.App.Properties;
using QuickProxy.App.Tests.Fakes;
using QuickProxy.App.ViewModels;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Tests.ViewModels;

/// <summary>
/// Dragging an executable onto the applications page is the fastest path from
/// "I have this program" to "QuickProxy can launch it with the proxy". Each
/// dropped .exe becomes a ready-to-save row whose name, executable and working
/// directory are already filled in, because asking the user to retype what the
/// filesystem already told us defeats the point of the gesture.
/// </summary>
public sealed class SettingsViewModelDropTests
{
    private static SettingsViewModel Create(IEnumerable<AppEntry>? applications = null) =>
        new(
            new AppConfig(1, AppConfig.Default.ProxyAddress, applications?.ToArray() ?? [], language: "zh-CN"),
            new RecordingConfigStore(),
            static (_, _) => Task.CompletedTask,
            new RecordingNotifier(),
            new RecordingFilePicker(),
            new RecordingAutoStartService());

    [Fact]
    public void DroppingAnExecutableAddsASelectedRowWithNamePathAndWorkingDirectory()
    {
        var viewModel = Create();

        var added = viewModel.AddDroppedExecutables([@"C:\Apps\Discord\Discord.exe"]);

        Assert.Equal(1, added);
        var editor = Assert.Single(viewModel.Applications);
        Assert.Same(editor, viewModel.SelectedApplication);
        Assert.Equal(@"C:\Apps\Discord\Discord.exe", editor.ExecutablePath);
        // The file name without its extension is what the user would have typed.
        Assert.Equal("Discord", editor.Name);
        // The working directory defaults to where the executable lives, which is
        // what a launcher needs for programs that load siblings relative to cwd.
        Assert.Equal(@"C:\Apps\Discord", editor.WorkingDirectory);
        Assert.True(editor.IsConfigured);
    }

    [Fact]
    public void DroppingSeveralExecutablesAddsEveryOneOfThemInOrder()
    {
        var viewModel = Create();

        var added = viewModel.AddDroppedExecutables(
        [
            @"C:\Apps\Discord\Discord.exe",
            @"D:\Tools\Code\Code.exe",
        ]);

        Assert.Equal(2, added);
        Assert.Equal(
            [@"C:\Apps\Discord\Discord.exe", @"D:\Tools\Code\Code.exe"],
            viewModel.Applications.Select(application => application.ExecutablePath));
        Assert.Equal("Code", viewModel.SelectedApplication?.Name);
    }

    [Fact]
    public void DroppingAFolderOrNonExecutableIsIgnoredAndReported()
    {
        var viewModel = Create();

        var added = viewModel.AddDroppedExecutables(
        [
            @"C:\Apps",
            @"C:\Apps\Discord\readme.txt",
            @"C:\Apps\Discord\Discord.exe",
        ]);

        Assert.Equal(1, added);
        Assert.Equal("Discord", Assert.Single(viewModel.Applications).Name);
        // Silently ignoring the rest would look like the drop was dropped.
        Assert.True(viewModel.HasError);
        Assert.Equal(Resources.ApplicationsDropIgnored, viewModel.ErrorMessage);
    }

    [Fact]
    public void DroppingOnlyUnsupportedItemsLeavesTheListUntouchedButExplains()
    {
        var viewModel = Create();

        var added = viewModel.AddDroppedExecutables([@"C:\Apps"]);

        Assert.Equal(0, added);
        Assert.Empty(viewModel.Applications);
        Assert.Null(viewModel.SelectedApplication);
        Assert.True(viewModel.HasError);
    }

    [Fact]
    public void DroppingMarksTheDraftDirtySoSaveIsOffered()
    {
        var viewModel = Create();
        Assert.False(viewModel.IsDirty);

        viewModel.AddDroppedExecutables([@"C:\Apps\Discord\Discord.exe"]);

        Assert.True(viewModel.IsDirty);
    }

    [Fact]
    public void DroppingIgnoresDuplicatesOfAnAlreadyConfiguredExecutable()
    {
        var viewModel = Create([
            new AppEntry(Guid.NewGuid(), "Discord", @"C:\Apps\Discord\Discord.exe", string.Empty, null),
        ]);

        var added = viewModel.AddDroppedExecutables([@"C:\Apps\Discord\Discord.exe"]);

        // Re-dropping the same program must not create a second identical row.
        Assert.Equal(0, added);
        Assert.Single(viewModel.Applications);
        Assert.Equal(Resources.ApplicationsDropDuplicate, viewModel.ErrorMessage);
    }

    [Theory]
    [InlineData(@"C:\Apps\Discord\Discord.exe", @"C:\Apps\Discord")]
    [InlineData(@"C:\Apps\Discord.EXE", @"C:\Apps")]
    [InlineData(@"D:\a\b\c.exe", @"D:\a\b")]
    public void TheWorkingDirectoryFollowsTheExecutableFolder(string executable, string expectedDirectory)
    {
        var viewModel = Create();

        viewModel.AddDroppedExecutables([executable]);

        Assert.Equal(expectedDirectory, Assert.Single(viewModel.Applications).WorkingDirectory);
    }
}
