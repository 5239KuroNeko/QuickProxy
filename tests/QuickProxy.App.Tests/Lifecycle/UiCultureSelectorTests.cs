using System.Globalization;
using QuickProxy.App.Lifecycle;

namespace QuickProxy.App.Tests.Lifecycle;

public sealed class UiCultureSelectorTests
{
    [Theory]
    [InlineData("zh-CN")]
    [InlineData("en")]
    [InlineData("ja")]
    public void ExplicitLanguageSelectsItsOwnCulture(string language)
    {
        // An explicit choice wins even where the system culture says otherwise.
        Assert.Equal(language, UiCultureSelector.Select(language, new CultureInfo("fr-FR")).Name);
    }

    [Theory]
    [InlineData("zh-CN", "zh-CN")]
    [InlineData("zh-TW", "zh-CN")]
    [InlineData("ja-JP", "ja")]
    [InlineData("en-GB", "en")]
    [InlineData("fr-FR", "en")]
    [InlineData("", "en")]
    public void FollowSystemMapsTheCurrentUiCulture(string systemCulture, string expected)
    {
        var system = new CultureInfo(systemCulture);

        Assert.Equal(expected, SystemCultureLanguage(system));
    }

    private static string SystemCultureLanguage(CultureInfo system) =>
        UiCultureSelector.Select(language: null, system).Name;
}
