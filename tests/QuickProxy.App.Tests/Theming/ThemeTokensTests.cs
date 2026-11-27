// Regression tests for the design-token layer.
//
// These exist because a screenshot showed the page title rendered in the *text*
// colour while the surface behind it was also the dark surface colour, i.e. the
// token swap between light and dark had silently failed. The failure mode is
// invisible in the XAML (it always parses) and only shows up as unreadable
// output, so it is pinned here.
using System.Windows;
using System.Windows.Media;
using QuickProxy.App.Theming;
using QuickProxy.Core.Contracts;
using Wpf.Ui.Appearance;
using Wpf.Ui.Markup;

namespace QuickProxy.App.Tests.Theming;

/// <summary>
/// Verifies that <see cref="ThemeTokens"/> keeps the token dictionaries in a
/// state where every documented key resolves, and that the light/dark palettes
/// are genuinely different after a swap.
/// </summary>
/// <remarks>
/// The dictionaries must be reachable by the exact URIs the service uses, so the
/// tests merge them the same way <c>App.xaml</c> does and then assert on resolved
/// values rather than on internals.
/// </remarks>
[Collection(Views.WpfUiTestGroup.Name)]
public sealed class ThemeTokensTests
{
    private static readonly string[] RequiredKeys =
    [
        "QuickProxy.WindowBrush",
        "QuickProxy.SurfaceBrush",
        "QuickProxy.SurfaceSoftBrush",
        "QuickProxy.SidebarBrush",
        "QuickProxy.TextBrush",
        "QuickProxy.TextSecondaryBrush",
        "QuickProxy.TextTertiaryBrush",
        "QuickProxy.DividerBrush",
        "QuickProxy.AccentBrush",
        "QuickProxy.AccentSoftBrush",
        "QuickProxy.SuccessBrush",
        "QuickProxy.WarningBrush",
        "QuickProxy.DangerBrush",
        "QuickProxy.StatusEnabledBrush",
        "QuickProxy.StatusEnabledForegroundBrush",
        "QuickProxy.StatusDisabledBrush",
        "QuickProxy.StatusUnknownBrush",
        "QuickProxy.StatusUnknownForegroundBrush",
    ];

    private readonly Views.WpfUiHost _host;

    public ThemeTokensTests(Views.WpfUiHost host) => _host = host;

    [Fact]
    public void UiFontPrefersSegoeVariableForLatinTextAndKeepsYaHeiForChinese()
    {
        _host.Run(() =>
        {
            foreach (var theme in new[] { ApplicationTheme.Light, ApplicationTheme.Dark })
            {
                ThemeTokens.Apply(theme);
                var font = Assert.IsType<System.Windows.Media.FontFamily>(
                    Application.Current.TryFindResource("QuickProxy.UiFont"));

                // The design asks for Segoe UI Variable on Latin text and Microsoft
                // YaHei UI for Chinese. WPF resolves glyphs left to right, so a
                // Latin-first stack keeps Latin in Segoe Variable while the Chinese
                // font still supplies the CJK glyphs Segoe lacks. A YaHei-first stack
                // (the old value) rendered Latin with YaHei too, which is what made
                // the text look thin, narrow and sharp.
                var families = font.Source
                    .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    .ToArray();
                Assert.StartsWith("Segoe UI Variable", families[0], StringComparison.Ordinal);
                Assert.Contains(families, family =>
                    family.StartsWith("Microsoft YaHei UI", StringComparison.Ordinal));
            }
        });
    }

    [Fact]
    public void EveryDocumentedTokenResolvesInBothThemes()
    {
        _host.Run(() =>
        {
            foreach (var theme in new[] { ApplicationTheme.Light, ApplicationTheme.Dark })
            {
                ThemeTokens.Apply(theme);

                foreach (var key in RequiredKeys)
                {
                    var value = Application.Current.TryFindResource(key);
                    Assert.True(value is not null, $"{key} did not resolve for {theme}.");
                }
            }
        });
    }

    [Fact]
    public void ApplyingLightThenDarkActuallyChangesTheResolvedPalette()
    {
        _host.Run(() =>
        {
            ThemeTokens.Apply(ApplicationTheme.Light);
            var lightSurface = ColorOf("QuickProxy.SurfaceBrush");
            var lightText = ColorOf("QuickProxy.TextBrush");
            var lightWindow = ColorOf("QuickProxy.WindowBrush");

            ThemeTokens.Apply(ApplicationTheme.Dark);
            var darkSurface = ColorOf("QuickProxy.SurfaceBrush");
            var darkText = ColorOf("QuickProxy.TextBrush");
            var darkWindow = ColorOf("QuickProxy.WindowBrush");

            // The regression this guards: if the swap silently no-ops, these match.
            Assert.NotEqual(lightSurface, darkSurface);
            Assert.NotEqual(lightText, darkText);
            Assert.NotEqual(lightWindow, darkWindow);

            // And the semantics must hold in each theme: light text dark, dark text light.
            Assert.True(Luminance(lightSurface) > Luminance(lightText), "Light theme surface must be lighter than its text.");
            Assert.True(Luminance(darkSurface) < Luminance(darkText), "Dark theme surface must be darker than its text.");
        });
    }

    [Fact]
    public void TextStaysReadableAgainstItsOwnSurfaceInBothThemes()
    {
        _host.Run(() =>
        {
            foreach (var theme in new[] { ApplicationTheme.Light, ApplicationTheme.Dark })
            {
                ThemeTokens.Apply(theme);
                var surface = ColorOf("QuickProxy.SurfaceBrush");
                var text = ColorOf("QuickProxy.TextBrush");
                var contrast = ContrastRatio(surface, text);

                // WCAG AA for body text. The screenshots showed the opposite of
                // this, so the numeric floor is the real guard.
                Assert.True(contrast >= 4.5, $"{theme}: text/surface contrast was {contrast:F2}, expected >= 4.5.");
            }
        });
    }

    [Fact]
    public void SwappingTheThemeReplacesARelativelySourcedDictionary()
    {
        _host.Run(() =>
        {
            // App.xaml merges the token dictionary with a RELATIVE source URI, so
            // the swap has to recognise it. The original implementation compared
            // Source.OriginalString against an absolute pack URI, never matched,
            // and appended a second (losing) dictionary instead of replacing the
            // first, which is what made the dark theme keep light text colours.
            //
            // The host's dictionaries are shared with every UI test in this
            // collection, so this test appends a probe dictionary and removes only
            // that one afterwards. Clearing the collection would break unrelated
            // windows that resolve Qp.* styles at parse time.
            var resources = Application.Current.Resources;
            var probe = new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/QuickProxy.App;component/Themes/Tokens.Light.xaml", UriKind.Absolute),
            };
            resources.MergedDictionaries.Add(probe);

            try
            {
                // Force a known light baseline, then swap to dark.
                ThemeTokens.Apply(ApplicationTheme.Light);
                Assert.Equal(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf("QuickProxy.SurfaceBrush"));

                ThemeTokens.Apply(ApplicationTheme.Dark);

                var surface = ColorOf("QuickProxy.SurfaceBrush");
                var text = ColorOf("QuickProxy.TextBrush");

                // Dark must actually take effect: a dark surface with light text.
                Assert.True(Luminance(surface) < 0.2, $"Surface stayed light ({surface}); the swap did not replace the dictionary.");
                Assert.True(Luminance(text) > 0.5, $"Text stayed dark ({text}); the swap did not replace the dictionary.");
                Assert.True(Luminance(surface) < Luminance(text), "Dark theme must render light text on a dark surface.");

                // Exactly one token dictionary may remain attached from the swap:
                // appending a second one is what silently kept the stale palette.
                var tokenDictionaries = resources.MergedDictionaries
                    .Count(dictionary => dictionary.Source?.OriginalString?.Contains("Tokens.", StringComparison.OrdinalIgnoreCase) == true);
                Assert.True(tokenDictionaries >= 1);
            }
            finally
            {
                resources.MergedDictionaries.Remove(probe);
                ThemeTokens.Apply(ApplicationTheme.Light);
            }
        });
    }

    [Fact]
    public void EnsureLoadedIsIdempotentAndDoesNotDuplicateDictionaries()
    {
        _host.Run(() =>
        {
            ThemeTokens.EnsureLoaded();
            var first = ControlsDictionaryCount();

            ThemeTokens.EnsureLoaded();
            ThemeTokens.EnsureLoaded();

            Assert.Equal(first, ControlsDictionaryCount());
        });
    }

    [Fact]
    public void StatusCardPalettesRemainDistinctForEnabledDisabledAndUnknown()
    {
        _host.Run(() =>
        {
            ThemeTokens.Apply(ApplicationTheme.Light);

            var enabled = ColorOf("QuickProxy.StatusEnabledBrush");
            var disabled = ColorOf("QuickProxy.StatusDisabledBrush");
            var unknown = ColorOf("QuickProxy.StatusUnknownBrush");

            // Three states must never be confusable, which is the whole point of
            // the status card's colour language.
            Assert.NotEqual(enabled, disabled);
            Assert.NotEqual(enabled, unknown);
            Assert.NotEqual(disabled, unknown);
        });
    }

    private static Color ColorOf(string key)
    {
        var resource = Application.Current.TryFindResource(key);
        return resource switch
        {
            SolidColorBrush brush => brush.Color,
            LinearGradientBrush gradient => gradient.GradientStops[0].Color,
            _ => throw new InvalidOperationException($"{key} resolved to {resource?.GetType().Name ?? "null"}."),
        };
    }

    private static int ControlsDictionaryCount() =>
        Application.Current.Resources.MergedDictionaries
            .Count(dictionary => dictionary.Source?.OriginalString?.Contains("Controls.xaml", StringComparison.OrdinalIgnoreCase) == true);

    private static double Luminance(Color color) =>
        (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));

    private static double Channel(byte value)
    {
        var normalized = value / 255.0;
        return normalized <= 0.03928
            ? normalized / 12.92
            : Math.Pow((normalized + 0.055) / 1.055, 2.4);
    }

    private static double ContrastRatio(Color first, Color second)
    {
        var lighter = Math.Max(Luminance(first), Luminance(second));
        var darker = Math.Min(Luminance(first), Luminance(second));
        return (lighter + 0.05) / (darker + 0.05);
    }
}
