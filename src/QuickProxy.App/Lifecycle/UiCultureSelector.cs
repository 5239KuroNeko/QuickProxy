using System.Globalization;

namespace QuickProxy.App.Lifecycle;

/// <summary>
/// Maps the persisted language choice (or the system UI culture when none is
/// saved) to the UI culture whose resources this process loads at startup.
/// </summary>
public static class UiCultureSelector
{
    /// <summary>
    /// Explicit zh-CN/en/ja win; no choice follows the system culture, treating
    /// any Chinese variant as zh-CN, Japanese as ja and everything else as en.
    /// </summary>
    public static CultureInfo Select(string? language, CultureInfo systemCulture)
    {
        ArgumentNullException.ThrowIfNull(systemCulture);

        var code = language switch
        {
            "zh-CN" => "zh-CN",
            "en" => "en",
            "ja" => "ja",
            _ => systemCulture.Name switch
            {
                var name when name.StartsWith("zh", StringComparison.OrdinalIgnoreCase) => "zh-CN",
                var name when name.StartsWith("ja", StringComparison.OrdinalIgnoreCase) => "ja",
                _ => "en",
            },
        };

        return CultureInfo.GetCultureInfo(code);
    }
}
