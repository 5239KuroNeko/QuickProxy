using QuickProxy.App.Lifecycle;

namespace QuickProxy.App.Tests.Lifecycle;

public sealed class StartupArgsTests
{
    [Fact]
    public void ParsesLaunchAppGuid()
    {
        var id = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var args = StartupArgs.Parse([$"--launch-app={id:D}"]);

        Assert.Equal(id, args.LaunchAppId);
        Assert.False(args.Minimized);
        Assert.Equal(0, args.DelaySeconds);
    }

    [Fact]
    public void IgnoresInvalidLaunchAppGuid()
    {
        var args = StartupArgs.Parse(["--launch-app=not-a-guid"]);

        Assert.Null(args.LaunchAppId);
    }

    [Fact]
    public void KeepsMinimizedAndDelayAlongsideLaunchApp()
    {
        var id = Guid.NewGuid();
        var args = StartupArgs.Parse(
        [
            "--minimized",
            "--delay=5",
            $"--launch-app={id:D}",
        ]);

        Assert.True(args.Minimized);
        Assert.Equal(5, args.DelaySeconds);
        Assert.Equal(id, args.LaunchAppId);
    }
}
