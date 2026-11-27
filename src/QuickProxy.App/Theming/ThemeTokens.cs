using System.Windows;
using QuickProxy.Core.Contracts;
using Wpf.Ui.Appearance;
using WpfApplication = System.Windows.Application;
using WpfWindow = System.Windows.Window;

namespace QuickProxy.App.Theming;

/// <summary>
/// Owns the QuickProxy design-token dictionaries and keeps them in sync with the
/// WPF-UI application theme. Views resolve colour through DynamicResource, so
/// replacing one dictionary repaints every open window without recreating them.
/// </summary>
/// <remarks>
/// The dictionaries are looked up by <see cref="Uri"/> rather than by index so a
/// host that merges extra resources (the UI tests merge only these) still swaps
/// the intended one, and a missing dictionary degrades to a no-op instead of
/// throwing during window construction.
/// </remarks>
public static class ThemeTokens
{
    private static readonly Uri LightUri = new(
        "pack://application:,,,/QuickProxy.App;component/Themes/Tokens.Light.xaml",
        UriKind.Absolute);

    private static readonly Uri DarkUri = new(
        "pack://application:,,,/QuickProxy.App;component/Themes/Tokens.Dark.xaml",
        UriKind.Absolute);

    private static readonly Uri ControlsUri = new(
        "pack://application:,,,/QuickProxy.App;component/Themes/Controls.xaml",
        UriKind.Absolute);

    /// <summary>
    /// Installs both token dictionaries and the control styles if they are not
    /// already present. Adding twice would double every implicit style, so the
    /// presence check is part of the contract, not an optimisation.
    /// </summary>
    /// <remarks>
    /// App.xaml already merges both dictionaries for the real application; this
    /// method exists so any other host (the resource-only WPF test host, or a
    /// future derived shell) can reach the same visual baseline by calling it.
    /// </remarks>
    public static void EnsureLoaded(WpfApplication? application = null)
    {
        var target = application ?? WpfApplication.Current;
        if (target is null)
        {
            return;
        }

        var resources = target.Resources;
        if (Find(resources, ControlsFileName) is null)
        {
            resources.MergedDictionaries.Add(new ResourceDictionary { Source = ControlsUri });
        }

        EnsureTokens(resources, ApplicationThemeManager.GetAppTheme() == ApplicationTheme.Dark);
    }

    /// <summary>Swaps the token dictionary to match an applied application theme.</summary>
    public static void Apply(ApplicationTheme theme) =>
        EnsureTokens((WpfApplication.Current?.Resources)!, theme == ApplicationTheme.Dark);

    /// <summary>
    /// Applies the theme choice stored in the configuration. The window theme is
    /// saved as an explicit preference, so "follow system" is resolved once at
    /// startup exactly like the previous shell did.
    /// </summary>
    public static void ApplySavedPreference(WindowThemePreference preference)
    {
        var theme = preference switch
        {
            WindowThemePreference.Light => ApplicationTheme.Light,
            WindowThemePreference.Dark => ApplicationTheme.Dark,
            _ => ApplicationThemeManager.GetSystemTheme() switch
            {
                SystemTheme.Light => ApplicationTheme.Light,
                SystemTheme.Dark => ApplicationTheme.Dark,
                _ => ApplicationThemeManager.GetAppTheme(),
            },
        };

        ApplicationThemeManager.Apply(theme);
        Apply(theme);
    }

    private static void EnsureTokens(ResourceDictionary resources, bool dark)
    {
        var wanted = dark ? TokensFileName.Dark : TokensFileName.Light;
        var unwanted = dark ? TokensFileName.Light : TokensFileName.Dark;

        var current = Find(resources, wanted);
        var stale = Find(resources, unwanted);

        if (current is not null && stale is null)
        {
            return;
        }

        var replacement = new ResourceDictionary
        {
            Source = new Uri(
                (dark ? DarkUri : LightUri).OriginalString,
                UriKind.Absolute),
        };

        // Both dictionaries can be present at once: a previous swap may have
        // appended one while a relative declaration already supplied the other,
        // and MergedDictionaries resolves later entries first. Leaving the stale
        // palette in place is what made dark mode keep light-theme colours, so it
        // is always removed rather than merely shadowed.
        var insertAt = -1;
        if (current is not null)
        {
            insertAt = resources.MergedDictionaries.IndexOf(current);
            resources.MergedDictionaries.Remove(current);
        }

        if (stale is not null)
        {
            var staleIndex = resources.MergedDictionaries.IndexOf(stale);
            if (insertAt < 0 || staleIndex < insertAt)
            {
                insertAt = staleIndex;
            }

            resources.MergedDictionaries.Remove(stale);
        }

        // Keep the token dictionary ahead of the control styles that consume it.
        resources.MergedDictionaries.Insert(insertAt < 0 ? 0 : insertAt, replacement);
    }

    /// <summary>File names of the token dictionaries, matched case-insensitively.</summary>
    private static class TokensFileName
    {
        public const string Light = "Tokens.Light.xaml";

        public const string Dark = "Tokens.Dark.xaml";
    }

    private const string ControlsFileName = "Controls.xaml";

    /// <summary>
    /// Finds a merged dictionary by the FILE NAME of its source.
    /// </summary>
    /// <remarks>
    /// Comparing <c>Source.OriginalString</c> byte-for-byte was the bug that made
    /// dark mode fail in the shipped app: <c>App.xaml</c> merges the tokens with a
    /// relative URI ("Themes/Tokens.Light.xaml") while this service looks for an
    /// absolute pack URI ("pack://application:,,,/QuickProxy.App;component/Themes/
    /// Tokens.Light.xaml"). The strings never matched, so the swap appended a
    /// second dictionary instead of replacing the first, the earlier (light)
    /// tokens kept winning, and dark-mode text was drawn in light-theme colours.
    ///
    /// Matching on the trailing file name is layout-agnostic, so it works for both
    /// relative and absolute sources.
    /// </remarks>
    private static ResourceDictionary? Find(ResourceDictionary resources, string fileName)
    {
        foreach (var dictionary in resources.MergedDictionaries)
        {
            if (dictionary.Source?.OriginalString is not { } source)
            {
                continue;
            }

            var normalized = source.Replace('\\', '/');
            if (normalized.EndsWith("/" + fileName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(normalized, fileName, StringComparison.OrdinalIgnoreCase))
            {
                return dictionary;
            }
        }

        return null;
    }
}
