using QuickProxy.App.Models;
using QuickProxy.App.Services;
using QuickProxy.App.ViewModels;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Tests.ViewModels;

/// <summary>
/// Quick panel rows reuse the same icon provider as the settings list so a
/// glance at the tray panel shows the program's own icon, not only a monogram.
/// </summary>
public sealed class QuickPanelApplicationIconTests
{
    [Fact]
    public void UsesProviderIconWhenAvailable()
    {
        var provider = new StubIconProvider { Icon = new object() };
        var entry = new AppEntry(Guid.NewGuid(), "Antigravity", @"C:\Apps\Antigravity.exe", null, null);

        var row = new QuickPanelApplication(entry, provider);

        Assert.Same(provider.Icon, row.Icon);
        Assert.True(row.HasIcon);
        Assert.Equal(@"C:\Apps\Antigravity.exe", provider.LastPath);
    }

    [Fact]
    public void FallsBackToMonogramWhenProviderReturnsNull()
    {
        var entry = new AppEntry(Guid.NewGuid(), "Antigravity", @"C:\Apps\Missing.exe", null, null);

        var row = new QuickPanelApplication(entry, new StubIconProvider { Icon = null });

        Assert.Null(row.Icon);
        Assert.False(row.HasIcon);
        Assert.Equal("A", row.Initial);
    }

    [Fact]
    public void ViewModelPassesProviderIntoRows()
    {
        var provider = new StubIconProvider { Icon = new object() };
        var menu = TrayMenuViewModelFor(
            new AppEntry(Guid.NewGuid(), "Antigravity", @"C:\Apps\Antigravity.exe", null, null));

        var panel = new QuickPanelViewModel(menu, iconProvider: provider);

        Assert.True(panel.Applications[0].HasIcon);
        Assert.Same(provider.Icon, panel.Applications[0].Icon);
    }

    private static TrayMenuViewModel TrayMenuViewModelFor(AppEntry application)
    {
        var config = new AppConfig(1, "http://127.0.0.1:7890", [application]);
        return new TrayMenuViewModel(config, snapshot: null);
    }

    private sealed class StubIconProvider : IApplicationIconProvider
    {
        public object? Icon { get; set; }

        public string? LastPath { get; private set; }

        public object? GetIcon(string executablePath)
        {
            LastPath = executablePath;
            return Icon;
        }
    }
}
