// Diagnoses how the design tokens actually resolve when the real application
// merges its dictionaries and applies a saved theme preference. This reproduces
// App.xaml's merge list exactly (relative URIs) and then inspects what each
// token name resolves to, so a token-swap failure is measurable instead of
// being guessed at from a screenshot.
using System.Windows;
using System.Windows.Media;
using Wpf.Ui.Appearance;
using Wpf.Ui.Markup;
using Application = System.Windows.Application;
using QuickProxy.App.Theming;

namespace RenderScreenshots;

internal static class ThemeDiagnostics
{
    public static void Run()
    {
        // Only one Application may exist per AppDomain, so the existing instance is
        // reconfigured in place instead of constructing a second one.
        var application = Application.Current
            ?? throw new InvalidOperationException("An Application instance is required.");

        foreach (var preference in new[]
                 {
                     QuickProxy.Core.Contracts.WindowThemePreference.Light,
                     QuickProxy.Core.Contracts.WindowThemePreference.Dark,
                     QuickProxy.Core.Contracts.WindowThemePreference.System,
                 })
        {
            application.Resources.MergedDictionaries.Clear();

            // Exactly App.xaml's list, including its RELATIVE source URIs.
            application.Resources.MergedDictionaries.Add(new ThemesDictionary { Theme = ApplicationTheme.Dark });
            application.Resources.MergedDictionaries.Add(new ControlsDictionary());
            application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("Themes/Tokens.Light.xaml", UriKind.Relative) });
            application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("Themes/Controls.xaml", UriKind.Relative) });

            Console.WriteLine($"--- preference = {preference} ---");
            Console.WriteLine("  before apply:");
            Dump(application, "    ");

            ThemeTokens.ApplySavedPreference(preference);

            Console.WriteLine("  after apply:");
            Dump(application, "    ");

            Console.WriteLine("  merged dictionaries:");
            foreach (var dictionary in application.Resources.MergedDictionaries)
            {
                Console.WriteLine($"    - {dictionary.Source?.OriginalString ?? "<inline>"}");
            }
        }
    }

    private static void Dump(Application application, string indent)
    {
        foreach (var key in new[]
                 {
                     "QuickProxy.WindowBrush",
                     "QuickProxy.SurfaceBrush",
                     "QuickProxy.SidebarBrush",
                     "QuickProxy.TextBrush",
                     "QuickProxy.AccentBrush",
                 })
        {
            var value = application.TryFindResource(key);
            var color = value is SolidColorBrush brush
                ? brush.Color.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : value?.ToString() ?? "<unresolved>";
            Console.WriteLine($"{indent}{key,-32} = {color}");
        }
    }
}
