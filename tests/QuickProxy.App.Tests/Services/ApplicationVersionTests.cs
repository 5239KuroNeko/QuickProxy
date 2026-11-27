using QuickProxy.App.Properties;
using QuickProxy.App.Services;

namespace QuickProxy.App.Tests.Services;

public sealed class ApplicationVersionTests
{
    [Fact]
    public void CurrentIsANonEmptyComparableLabelWithoutSourceRevision()
    {
        Assert.False(string.IsNullOrWhiteSpace(ApplicationVersion.Current));
        Assert.DoesNotContain('+', ApplicationVersion.Current);
    }

    [Fact]
    public void ShellCaptionPrefixesTheVersion()
    {
        var caption = Resources.ShellVersionFormat.Replace(
            "{0}",
            ApplicationVersion.Current,
            StringComparison.Ordinal);

        Assert.Equal("v" + ApplicationVersion.Current, caption);
    }
}
