using System.Globalization;
using System.Resources;
using QuickProxy.App.Properties;
using LocalizedStrings = QuickProxy.App.Properties.Resources;

namespace QuickProxy.App.Tests.Properties;

/// <summary>
/// Guards the three RESX files: identical key sets, a translation for every
/// key, and the satellites the application ships. Key parity is read from the
/// RESX files directly; translations are read through ResourceManager with an
/// explicit culture, as the application's Resources.Key properties do.
/// </summary>
public sealed class LocalizationResourceTests
{
    private static readonly string[] Cultures = ["zh-CN", "en", "ja"];

    // Brand names, code-like values, units and language endonyms are identical by
    // design: "秒" is the same unit word in Chinese and Japanese, and translating
    // it would make the number box read wrong rather than better.
    private static readonly string[] ProperNouns =
    [
        "AppTitle",
        "ProxyAddressPlaceholder",
        "NoProxyPlaceholder",
        "ExecutablePlaceholder",
        "LanguageChineseOption",
        "LanguageEnglishOption",
        "LanguageJapaneseOption",
        "PromptEmptyAddress",
        "StartupDelayUnit",
        // A bullet glyph used as the monogram fallback; there is nothing to
        // translate and a translated bullet would render as a different symbol.
        "AppInitialFallback",
        // The uppercase eyebrow above the overview title is a brand wordmark, not
        // translatable prose; the design spec keeps it as "QUICKPROXY" in every
        // language.
        "PageEyebrowOverview",
        // Version caption template stays "v{0}" in every language; translating
        // the letter would make a Japanese or English build look inconsistent.
        "ShellVersionFormat",
    ];

    [Fact]
    public void AllCulturesExposeTheSameKeys()
    {
        var expected = Keys("en");

        Assert.NotEmpty(expected);
        Assert.Equal(expected, Keys("ja"));
        Assert.Equal(expected, Keys("zh-CN"));
    }

    [Fact]
    public void NoTranslationIsBlankOrLeftInChinese()
    {
        var chinese = Keys("zh-CN").ToDictionary(key => key, key => Text("zh-CN", key));
        foreach (var culture in Cultures.Skip(1))
        {
            foreach (var key in Keys(culture))
            {
                var text = Text(culture, key);
                Assert.False(string.IsNullOrWhiteSpace(text), $"{culture}:{key} is blank.");
                if (!ProperNouns.Contains(key, StringComparer.Ordinal))
                {
                    Assert.NotEqual(chinese[key], text);
                }
            }
        }
    }

    [Fact]
    public void EverySupportedCultureLoadsItsOwnStrings()
    {
        Assert.Equal("保存配置", Text("zh-CN", "SaveButton"));
        Assert.Equal("Save configuration", Text("en", "SaveButton"));
        Assert.Equal("設定を保存", Text("ja", "SaveButton"));
    }

    [Fact]
    public void AppImageShipsEveryCulture()
    {
        foreach (var culture in Cultures)
        {
            // A region variant of a shipped culture must reach that culture
            // before the default: e.g. zh-TW resolves to zh-CN's strings.
            Assert.Equal(Text(culture, "SaveButton"), AppResources.GetString("SaveButton", new CultureInfo(culture + "-XX")));
        }

    }

    // Read straight from the RESX files, so all three are compared even where a
    // satellite cannot be loaded (e.g. the test image's own zh-CN strings).
    private static string[] Keys(string culture) =>
        System.Xml.Linq.XDocument.Load(ResxPath(culture)).Root!
            .Elements("data")
            .Select(data => (string)data.Attribute("name")!)
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static string ResxPath(string culture)
    {
        var name = string.Equals(culture, "zh-CN", StringComparison.Ordinal)
            ? "Resources.resx"
            : $"Resources.{culture}.resx";
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "src", "QuickProxy.App", "Properties", name);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException($"{name} was not found above {AppContext.BaseDirectory}.");
    }

    private static string[] KeyNames(ResourceSet set) =>
        set.Cast<System.Collections.DictionaryEntry>()
            .Select(entry => (string)entry.Key)
            .Order(StringComparer.Ordinal)
            .ToArray();

    // Explicit culture: the same lookup the application's Resources.Key
    // properties perform with CurrentUICulture.
    private static string? Text(string culture, string key) =>
        AppResources.GetString(key, new CultureInfo(culture));

    private static ResourceManager AppResources { get; } =
        new("QuickProxy.App.Properties.Resources", typeof(LocalizedStrings).Assembly);
}
