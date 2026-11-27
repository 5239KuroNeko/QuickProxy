using System.Globalization;
using QuickProxy.App.Composition;
using QuickProxy.App.Lifecycle;
using QuickProxy.App.Services;
using QuickProxy.Core.Configuration;
using QuickProxy.Core.Contracts;
using UiResources = QuickProxy.App.Properties.Resources;

namespace QuickProxy.App;

[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "WPF Application disposes these fields in OnExit.")]
public partial class App : System.Windows.Application
{
    private readonly CancellationTokenSource _lifetime = new();
    private SingleInstanceGate? _gate;
    private AppRuntime? _runtime;

    protected override async void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);

        // Parse startup arguments before any UI is created so that --minimized
        // and --delay are honoured even on the very first window.
        var startupArgs = StartupArgs.Parse(e.Args);

        try
        {
            // --delay=N: wait N seconds so the network/desktop is ready.
            if (startupArgs.DelaySeconds > 0)
            {
                await Task.Delay(TimeSpan.FromSeconds(startupArgs.DelaySeconds), _lifetime.Token).ConfigureAwait(true);
            }

            _gate = new SingleInstanceGate();
            var dispatcher = new WpfDispatcher();
            var configDirectory = Configuration.ConfigDirectoryResolver.Resolve();
            var store = new JsonConfigStore(configDirectory);
            var recoveryPrompt = new WpfConfigurationRecoveryPrompt(dispatcher);

            // The saved language (or the system culture when none is saved) must
            // be in place before the first window or tray string is created. A
            // damaged configuration still opens in the best-guess language; the
            // recovery window does not need the saved choice.
            UseConfiguredCulture(await TryReadLanguageAsync(store).ConfigureAwait(true));

            // The saved window theme must likewise be applied before the first
            // window is created, otherwise the shell would flash the default and
            // then repaint. A read failure falls back to follow-system.
            Theming.ThemeTokens.ApplySavedPreference(await TryReadThemeAsync(store).ConfigureAwait(true));

            var bootstrap = new AppBootstrap(
                _gate,
                store,
                recoveryPrompt,
                (configuration, firstRun, _) =>
                {
                    var runtime = AppRuntime.Create(configuration, store, firstRun, startupArgs.Minimized);
                    runtime.Start();
                    _runtime = runtime;
                    return Task.CompletedTask;
                },
                () => ConfigPresenceProbe.IsConfigMissing(configDirectory));

            var outcome = await bootstrap.StartAsync(_lifetime.Token).ConfigureAwait(true);
            if (outcome != AppStartupOutcome.Primary)
            {
                Shutdown();
                return;
            }

            _gate.StartActivationListener(
                () => dispatcher.Post(() => _runtime?.ShowSettings()),
                _lifetime.Token);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            Shutdown();
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show(
                UiResources.StartupFailed.Replace("{0}", exception.Message, StringComparison.Ordinal),
                UiResources.AppTitle,
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
            Shutdown();
        }
    }

    /// <summary>
    /// Sets the UI culture for this process; the language selector documents that
    /// a change takes effect after a restart.
    /// </summary>
    internal static void UseConfiguredCulture(string? language)
    {
        var culture = UiCultureSelector.Select(language, CultureInfo.CurrentUICulture);
        // CurrentUICulture flows with ExecutionContext, not with the process.
        // Native tray input and later dispatcher work can retain the system
        // culture after async OnStartup returns, so pin all strongly typed
        // resource lookups (including XAML x:Static) to this startup choice.
        UiResources.Culture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    private static async Task<string?> TryReadLanguageAsync(JsonConfigStore store)
    {
        try
        {
            return (await store.LoadAsync(CancellationToken.None).ConfigureAwait(true)).Language;
        }
        catch (ConfigurationException)
        {
            // AppBootstrap owns the recovery prompt; the culture stays a guess.
            return null;
        }
    }

    private static async Task<WindowThemePreference> TryReadThemeAsync(JsonConfigStore store)
    {
        try
        {
            return (await store.LoadAsync(CancellationToken.None).ConfigureAwait(true)).Theme;
        }
        catch (ConfigurationException)
        {
            // Same rationale as the language: the recovery prompt owns the
            // failure, and a theme is never a reason to block startup.
            return WindowThemePreference.System;
        }
    }

    /// <summary>Startup arguments passed on the command line by the auto-start shortcut.</summary>
    private sealed record StartupArgs(bool Minimized, int DelaySeconds)
    {
        public static StartupArgs Parse(string[] args)
        {
            var minimized = false;
            var delay = 0;
            foreach (var arg in args)
            {
                if (string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase))
                {
                    minimized = true;
                }
                else if (arg.StartsWith("--delay=", StringComparison.OrdinalIgnoreCase) &&
                         int.TryParse(arg["--delay=".Length..], out var parsed) &&
                         parsed is >= 0 and <= 300)
                {
                    delay = parsed;
                }
            }

            return new StartupArgs(minimized, delay);
        }
    }

    protected override void OnExit(System.Windows.ExitEventArgs e)
    {
        try
        {
            _lifetime.Cancel();
            try
            {
                _runtime?.Dispose();
            }
            finally
            {
                _gate?.Dispose();
            }
        }
        finally
        {
            _lifetime.Dispose();
            base.OnExit(e);
        }
    }
}
