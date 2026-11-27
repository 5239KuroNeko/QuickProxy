using QuickProxy.Core.Contracts;

namespace QuickProxy.Core.Tests.Configuration;

public sealed class AppConfigLanguageTests
{
    [Fact]
    public void MissingLanguageMeansFollowSystem()
    {
        var config = new AppConfig(1, "http://127.0.0.1:7890", []);

        Assert.Null(config.Language);
        Assert.Null(AppConfig.Default.Language);
    }

    [Fact]
    public void ExplicitLanguageIsPreserved()
    {
        var config = new AppConfig(1, "http://127.0.0.1:7890", [], noProxy: null, language: "ja");

        Assert.Equal("ja", config.Language);
    }

    [Fact]
    public void BlankOrUnknownLanguageFallsBackToFollowSystem()
    {
        Assert.Null(new AppConfig(1, "http://127.0.0.1:7890", [], language: "   ").Language);
        Assert.Null(new AppConfig(1, "http://127.0.0.1:7890", [], language: "fr-FR").Language);
    }

    [Fact]
    public void SupportedLanguageCodesAreAccepted()
    {
        Assert.Equal("zh-CN", new AppConfig(1, "http://127.0.0.1:7890", [], language: "zh-CN").Language);
        Assert.Equal("en", new AppConfig(1, "http://127.0.0.1:7890", [], language: "en").Language);
    }
}
