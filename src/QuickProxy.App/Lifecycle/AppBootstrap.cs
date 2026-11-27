using QuickProxy.App.Properties;
using QuickProxy.App.Services;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Lifecycle;

public enum AppStartupOutcome
{
    Primary,
    Secondary,
    RecoveryCancelled,
}

/// <summary>
/// Single-instance and configuration-recovery gate. A secondary instance signals
/// the primary and returns before loading configuration or constructing any proxy,
/// tray, or runtime object. Recovery choices are always explicit; cancellation
/// exits without writing defaults or touching the system proxy. A genuinely
/// missing configuration is reported to the runtime as a first run so the app can
/// show its limitations/settings once, without writing a configuration file.
/// </summary>
public sealed class AppBootstrap
{
    private readonly ISingleInstanceGate _gate;
    private readonly IConfigStore _store;
    private readonly IConfigurationRecoveryPrompt _recoveryPrompt;
    private readonly Func<AppConfig, bool, CancellationToken, Task> _runtimeFactory;
    private readonly Func<bool>? _configMissingProbe;

    public AppBootstrap(
        ISingleInstanceGate gate,
        IConfigStore store,
        IConfigurationRecoveryPrompt recoveryPrompt,
        Func<AppConfig, bool, CancellationToken, Task> runtimeFactory,
        Func<bool>? configMissingProbe = null)
    {
        ArgumentNullException.ThrowIfNull(gate);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(recoveryPrompt);
        ArgumentNullException.ThrowIfNull(runtimeFactory);

        _gate = gate;
        _store = store;
        _recoveryPrompt = recoveryPrompt;
        _runtimeFactory = runtimeFactory;
        _configMissingProbe = configMissingProbe;
    }

    public async Task<AppStartupOutcome> StartAsync(CancellationToken cancellationToken)
    {
        if (!_gate.TryAcquirePrimary())
        {
            _gate.SignalActivation();
            return AppStartupOutcome.Secondary;
        }

        var load = await LoadWithRecoveryAsync(cancellationToken).ConfigureAwait(true);
        if (load.Configuration is null)
        {
            return AppStartupOutcome.RecoveryCancelled;
        }

        // A recovered/reset configuration always has a document on disk, so only a
        // successful direct load can be a genuine first run. The probe is absent in
        // tests that do not care and never writes anything.
        var isFirstRun = !load.Recovered && _configMissingProbe?.Invoke() == true;
        await _runtimeFactory(load.Configuration, isFirstRun, cancellationToken).ConfigureAwait(true);
        return AppStartupOutcome.Primary;
    }

    private async Task<(AppConfig? Configuration, bool Recovered)> LoadWithRecoveryAsync(
        CancellationToken cancellationToken)
    {
        var failure = await TryLoadAsync(cancellationToken).ConfigureAwait(true);
        if (failure.Configuration is not null)
        {
            return (failure.Configuration, false);
        }

        var pendingFailure = failure.Error!;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var choice = await _recoveryPrompt
                .AskAsync(pendingFailure, cancellationToken)
                .ConfigureAwait(true);

            if (choice == ConfigurationRecoveryChoice.Exit)
            {
                return (null, false);
            }

            try
            {
                var recovered = choice == ConfigurationRecoveryChoice.RestoreBackup
                    ? await _store.RestoreBackupAsync(cancellationToken).ConfigureAwait(true)
                    : await _store.ResetAsync(cancellationToken).ConfigureAwait(true);
                return (recovered, true);
            }
            catch (ConfigurationException exception)
            {
                pendingFailure = exception;
            }
            catch (Exception exception)
            {
                pendingFailure = new ConfigurationException(
                    ConfigurationErrorKind.Unreadable,
                    Resources.ErrorConfigurationRecoveryFailed.Replace("{0}", exception.Message, StringComparison.Ordinal),
                    exception);
            }
        }
    }

    private async Task<(AppConfig? Configuration, ConfigurationException? Error)> TryLoadAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            return (await _store.LoadAsync(cancellationToken).ConfigureAwait(true), null);
        }
        catch (ConfigurationException exception)
        {
            return (null, exception);
        }
    }
}
