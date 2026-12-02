using QuickProxy.App.Services;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Tests.Services;

public sealed class WindowsAppShortcutServiceTests
{
    [Theory]
    [InlineData("Discord", "Discord (quickproxy).lnk")]
    [InlineData("Bad:Name?*", "BadName (quickproxy).lnk")]
    [InlineData("   ", "App (quickproxy).lnk")]
    public void BuildFileNameSanitizesAndAppendsSuffix(string name, string expected) =>
        Assert.Equal(expected, WindowsAppShortcutService.BuildFileName(name));

    [Fact]
    public void CreateDesktopWritesExpectedShortcut()
    {
        string? writtenPath = null;
        string? target = null;
        string? arguments = null;
        string? icon = null;

        var id = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        var entry = new AppEntry(id, "Discord", @"C:\Apps\Discord\Discord.exe", null, null);
        var service = new WindowsAppShortcutService(
            () => @"C:\Tools\QuickProxy.App.exe",
            folder => folder == Environment.SpecialFolder.DesktopDirectory
                ? @"C:\Users\Example\Desktop"
                : throw new InvalidOperationException(folder.ToString()),
            _ => { },
            (path, t, a, _, i) =>
            {
                writtenPath = path;
                target = t;
                arguments = a;
                icon = i;
            });

        var result = service.Create(entry, AppShortcutLocation.Desktop);

        Assert.Equal(@"C:\Users\Example\Desktop\Discord (quickproxy).lnk", result);
        Assert.Equal(result, writtenPath);
        Assert.Equal(@"C:\Tools\QuickProxy.App.exe", target);
        Assert.Equal($"--launch-app={id:D}", arguments);
        Assert.Equal(@"C:\Apps\Discord\Discord.exe", icon);
    }

    [Fact]
    public void CreateStartMenuUsesQuickProxyProgramsFolder()
    {
        string? writtenPath = null;
        var entry = new AppEntry(Guid.NewGuid(), "Code", @"D:\Code\Code.exe", null, null);
        var service = new WindowsAppShortcutService(
            () => @"C:\Tools\QuickProxy.App.exe",
            folder => folder == Environment.SpecialFolder.ApplicationData
                ? @"C:\Users\Example\AppData\Roaming"
                : throw new InvalidOperationException(folder.ToString()),
            _ => { },
            (path, _, _, _, _) => writtenPath = path);

        service.Create(entry, AppShortcutLocation.StartMenu);

        Assert.Equal(
            @"C:\Users\Example\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\QuickProxy\Code (quickproxy).lnk",
            writtenPath);
    }
}
