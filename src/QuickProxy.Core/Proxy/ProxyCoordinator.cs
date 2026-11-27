using QuickProxy.Core.Configuration;
using QuickProxy.Core.Contracts;

namespace QuickProxy.Core.Proxy;

/// <summary>
/// Serializes system proxy decisions: observes snapshots, asks the user only when
/// an observed address difference cannot be proven equivalent, and writes through
/// a short write gate that re-reads and re-validates the state first.
/// </summary>
/// <remarks>
/// A prompt is never displayed while the write gate is held. Monitor
/// notifications invalidate the pending prompt immediately and then queue a
/// refresh; a confirmation that becomes stale (revision, observed state, exit
/// state or cancellation) is discarded without writing.
/// </remarks>
public sealed class ProxyCoordinator : IDisposable
{
    private readonly ISystemProxy _systemProxy;
    private readonly IProxyMonitor _monitor;
    private readonly IProxyPrompter _prompter;

    // Protects reads, decisions and exit state; never held while waiting for the
    // user. Released before the prompter is awaited.
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    // Serializes prompt display so at most one window is visible. A newer prompt
    // cancels the older prompt before waiting here, so the older window closes
    // promptly instead of queueing behind the user.
    private readonly SemaphoreSlim _promptGate = new(1, 1);

    private readonly object _sync = new();

    private ProxyEndpoint? _savedEndpoint;
    private long _revision;
    private long _readSequence;
    private long _publishedRead;
    private ProxySnapshot? _lastPublishedSnapshot;
    private Exception? _lastPublishedFailure;
    private bool? _lastObservedEnabled;
    private (string SavedServer, string ObservedServer)? _handledDifference;
    private (string SavedServer, string ObservedServer)? _pendingKeptDifference;
    private PromptSession? _activePrompt;
    private bool _exiting;
    private bool _exitSucceeded;
    private int _activeExitAttempts;
    private bool _disposed;
    private Exception? _lastExitFailure;
    private Task? _monitorRefresh;

    public ProxyCoordinator(ISystemProxy systemProxy, IProxyMonitor monitor, IProxyPrompter prompter)
    {
        ArgumentNullException.ThrowIfNull(systemProxy);
        ArgumentNullException.ThrowIfNull(monitor);
        ArgumentNullException.ThrowIfNull(prompter);

        _systemProxy = systemProxy;
        _monitor = monitor;
        _prompter = prompter;

        _monitor.Changed += OnMonitorChanged;
        _monitor.Start();
    }

    /// <summary>Raised with every successfully ordered observed snapshot.</summary>
    public event Action<ProxySnapshot>? SnapshotChanged;

    /// <summary>
    /// Raised when a read fails. The UI must show an unknown state instead of the
    /// previous enabled state.
    /// </summary>
    public event Action<Exception>? ReadFailed;

    /// <summary>
    /// Raised for background operation failures that have no awaiting caller, for
    /// example a monitor-triggered restore write. Foreground calls still throw.
    /// </summary>
    public event Action<Exception>? OperationFailed;

    /// <summary>
    /// The failure that made <see cref="TryExitAsync"/> return false, or null when
    /// the last exit attempt succeeded or has not run.
    /// </summary>
    public Exception? LastExitFailure
    {
        get
        {
            lock (_sync)
            {
                return _lastExitFailure;
            }
        }
    }

    /// <summary>
    /// The refresh task started by a monitor notification. Test and shutdown
    /// diagnostics only; production code must not depend on its completion.
    /// </summary>
    internal Task? PendingMonitorRefresh
    {
        get
        {
            lock (_sync)
            {
                return _monitorRefresh;
            }
        }
    }

    /// <summary>
    /// Reads the system state, publishes it and asks for a restore decision when an
    /// already enabled system proxy uses a different address. Never enables a
    /// disabled system proxy.
    /// </summary>
    public async Task RefreshAsync(ProxyEndpoint endpoint, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ThrowIfDisposed();
        NoteEndpoint(endpoint);

        await RefreshCoreAsync(endpoint, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Flips the current system proxy state. Enabling with a different external
    /// address asks first; disabling only clears the enabled flag and preserves the
    /// saved address. Writes are verified by the system proxy implementation.
    /// </summary>
    public async Task ToggleAsync(ProxyEndpoint endpoint, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ThrowIfDisposed();
        ThrowIfExiting();
        NoteEndpoint(endpoint);

        // The snapshot may be a stale concurrent read; the write gate re-reads and
        // aborts if the observed state no longer matches, so the decision is safe.
        var (snapshot, _) = await TryReadAsync(cancellationToken).ConfigureAwait(false);

        if (snapshot.Enabled)
        {
            await WriteCheckedAsync(
                endpoint,
                snapshot,
                revision: null,
                enabled: false,
                server: null,
                cancellationToken).ConfigureAwait(false);
            return;
        }

        if (string.IsNullOrEmpty(snapshot.Server) ||
            ProxyServerComparer.AreEquivalent(endpoint.ServerAddress, snapshot.Server))
        {
            var server = string.IsNullOrEmpty(snapshot.Server) ? endpoint.ServerAddress : null;
            await WriteCheckedAsync(
                endpoint,
                snapshot,
                revision: null,
                enabled: true,
                server: server,
                cancellationToken).ConfigureAwait(false);
            return;
        }

        await PromptForChoiceAsync(endpoint, snapshot, enableAfterChoice: true, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Disables only the system proxy, leaving the address untouched. Returns false
    /// when disabling or verifying failed; the monitor stays subscribed and the
    /// caller may retry.
    /// </summary>
    public async Task<bool> TryExitAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();

        lock (_sync)
        {
            if (_exitSucceeded)
            {
                return true;
            }

            // Suppress prompts before touching the gate so a waiting prompt cannot
            // restore an address during shutdown. Overlapping attempts share the
            // suppression; only the last one to finish may clear it on failure.
            _exiting = true;
            _revision++;
            _lastExitFailure = null;
            _activePrompt?.Invalidate();
            _activeExitAttempts++;
        }

        Exception? failure = null;
        try
        {
            await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                lock (_sync)
                {
                    if (_exitSucceeded)
                    {
                        return true;
                    }
                }

                await _systemProxy.SetStateAsync(false, null, cancellationToken).ConfigureAwait(false);
                var (snapshot, _) = await TryReadAsync(cancellationToken).ConfigureAwait(false);
                if (snapshot.Enabled)
                {
                    throw new SystemProxyException(
                        "The system proxy is still enabled after the exit write.");
                }

                lock (_sync)
                {
                    _exitSucceeded = true;
                    _lastExitFailure = null;
                }

                return true;
            }
            finally
            {
                ReleaseGate(_writeGate);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            failure = exception;
            return false;
        }
        finally
        {
            var terminalFailure = false;
            lock (_sync)
            {
                _activeExitAttempts--;
                if (!_exitSucceeded)
                {
                    if (failure is not null)
                    {
                        _lastExitFailure = failure as SystemProxyException ??
                            new SystemProxyException(
                                "Could not disable the system proxy while exiting.",
                                failure);
                    }

                    if (_activeExitAttempts == 0)
                    {
                        _exiting = false;
                        _revision++;
                        terminalFailure = failure is not null || _lastExitFailure is not null;
                    }
                }
            }

            if (terminalFailure)
            {
                // Do not await the refresh: the failed exit result must return
                // promptly and no prompt is awaited before returning false.
                ScheduleMonitorRefresh(defer: true);
            }
        }
    }

    public void Dispose()
    {
        PromptSession? active;
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _revision++;
            active = _activePrompt;
            _activePrompt = null;
        }

        active?.Invalidate();
        _monitor.Changed -= OnMonitorChanged;
        _monitor.Dispose();
        _writeGate.Dispose();
        _promptGate.Dispose();
        GC.SuppressFinalize(this);
    }

    private async Task RefreshCoreAsync(ProxyEndpoint endpoint, CancellationToken cancellationToken)
    {
        var (snapshot, accepted) = await TryReadAsync(cancellationToken).ConfigureAwait(false);
        if (!accepted)
        {
            return;
        }

        // A real observation change closes the pending window immediately. An
        // unchanged fallback tick must not disturb a prompt the user is reading.
        InvalidatePromptIfObservationChanged(snapshot);
        await ConsiderDifferenceAsync(endpoint, snapshot, cancellationToken).ConfigureAwait(false);
    }

    private async Task ConsiderDifferenceAsync(
        ProxyEndpoint endpoint,
        ProxySnapshot snapshot,
        CancellationToken cancellationToken)
    {
        bool shouldPrompt;
        lock (_sync)
        {
            if (_disposed || _exiting || _exitSucceeded)
            {
                return;
            }

            if (_savedEndpoint is null ||
                !string.Equals(_savedEndpoint.ServerAddress, endpoint.ServerAddress, StringComparison.Ordinal))
            {
                return;
            }

            shouldPrompt = snapshot.Enabled &&
                           !ProxyServerComparer.AreEquivalent(endpoint.ServerAddress, snapshot.Server) &&
                           !IsHandledLocked(endpoint, snapshot.Server) &&
                           !IsPendingKeptLocked(endpoint, snapshot.Server) &&
                           !HasMatchingActivePromptLocked(endpoint, snapshot);
        }

        if (!shouldPrompt)
        {
            return;
        }

        await PromptForChoiceAsync(endpoint, snapshot, enableAfterChoice: false, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task PromptForChoiceAsync(
        ProxyEndpoint endpoint,
        ProxySnapshot observed,
        bool enableAfterChoice,
        CancellationToken cancellationToken)
    {
        long revision;
        PromptSession session;
        PromptSession? previous;
        lock (_sync)
        {
            if (_disposed || _exiting || _exitSucceeded)
            {
                return;
            }

            revision = _revision;
            session = new PromptSession(observed, endpoint.ServerAddress, enableAfterChoice);
            previous = _activePrompt;
            _activePrompt = session;
        }

        // Invalidate the older prompt outside every gate so its window can close
        // immediately; the prompt gate then guarantees only one window is visible.
        previous?.Invalidate();
        using var externalRegistration = cancellationToken.Register(
            static state => ((PromptSession)state!).Cancel(),
            session);

        var acquired = false;
        try
        {
            await _promptGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            acquired = true;

            lock (_sync)
            {
                if (_disposed || _exiting || !ReferenceEquals(_activePrompt, session) || revision != _revision)
                {
                    return;
                }
            }

            ProxyChoice choice;
            try
            {
                choice = await _prompter.ConfirmAsync(
                    new ProxyPrompt(revision, observed, endpoint.ServerAddress, enableAfterChoice),
                    session.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (session.Invalidated)
            {
                return;
            }

            bool stillCurrent;
            lock (_sync)
            {
                stillCurrent = !_disposed &&
                               !_exiting &&
                               ReferenceEquals(_activePrompt, session) &&
                               revision == _revision;
            }

            if (!stillCurrent)
            {
                return;
            }

            if (choice == ProxyChoice.Cancel)
            {
                ResolveWithoutWrite(endpoint, observed, enableAfterChoice);
                return;
            }

            if (choice == ProxyChoice.KeepCurrent)
            {
                ResolveWithoutWrite(endpoint, observed, enableAfterChoice);
                if (!enableAfterChoice)
                {
                    return;
                }

                // A Keep on the enable path must not immediately ask again for the
                // address the user just kept. The pending key bridges the window
                // between this decision and the own-write observation.
                SetPendingKeptDifference(endpoint, observed.Server);
                try
                {
                    var written = await WriteCheckedAsync(
                        endpoint,
                        observed,
                        revision,
                        enabled: true,
                        server: null,
                        cancellationToken).ConfigureAwait(false);
                    ClearPendingKeptDifference(endpoint, observed.Server);
                    if (written)
                    {
                        RecordHandled(endpoint, observed.Server);
                    }
                }
                catch
                {
                    ClearPendingKeptDifference(endpoint, observed.Server);
                    throw;
                }

                return;
            }

            var enabled = enableAfterChoice ? true : (bool?)null;
            await WriteCheckedAsync(
                endpoint,
                observed,
                revision,
                enabled,
                endpoint.ServerAddress,
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (acquired)
            {
                ReleaseGate(_promptGate);
            }

            lock (_sync)
            {
                if (ReferenceEquals(_activePrompt, session))
                {
                    _activePrompt = null;
                }
            }

            session.Dispose();
        }
    }

    private void ResolveWithoutWrite(
        ProxyEndpoint endpoint,
        ProxySnapshot observed,
        bool enableAfterChoice)
    {
        if (!enableAfterChoice)
        {
            RecordHandled(endpoint, observed.Server);
        }
    }

    private async Task<bool> WriteCheckedAsync(
        ProxyEndpoint endpoint,
        ProxySnapshot expected,
        long? revision,
        bool? enabled,
        string? server,
        CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            long epoch;
            lock (_sync)
            {
                if (_disposed || _exiting || _exitSucceeded)
                {
                    return false;
                }

                if (revision is { } required && required != _revision)
                {
                    return false;
                }

                if (!MatchesSavedEndpointLocked(endpoint))
                {
                    return false;
                }

                // Even an explicit toggle passes revision=null, so capture the
                // epoch here to detect a config/exit change while the reread runs.
                epoch = _revision;
            }

            // Re-read under the gate: this is the stale-confirmation guard that
            // prevents an old answer from overwriting a newer external state.
            var (current, accepted) = await TryReadAsync(cancellationToken).ConfigureAwait(false);
            if (!accepted)
            {
                return false;
            }

            if (current.Enabled != expected.Enabled ||
                !string.Equals(current.Server, expected.Server, StringComparison.Ordinal))
            {
                return false;
            }

            // The reread awaited. Exit, disposal, a saved-endpoint change or any
            // other revision bump in that window must abort this write instead of
            // applying a decision for the state observed before the await.
            lock (_sync)
            {
                if (_disposed ||
                    _exiting ||
                    _exitSucceeded ||
                    epoch != _revision ||
                    (revision is { } requiredAfterRead && requiredAfterRead != _revision) ||
                    !MatchesSavedEndpointLocked(endpoint))
                {
                    return false;
                }
            }

            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                await _systemProxy.SetStateAsync(enabled, server, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                await PublishCurrentStateBestEffortAsync(cancellationToken).ConfigureAwait(false);
                throw;
            }

            await TryReadAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        finally
        {
            ReleaseGate(_writeGate);
        }
    }

    private bool MatchesSavedEndpointLocked(ProxyEndpoint endpoint) =>
        _savedEndpoint is not null &&
        string.Equals(_savedEndpoint.HttpUri, endpoint.HttpUri, StringComparison.Ordinal);

    private async Task PublishCurrentStateBestEffortAsync(CancellationToken cancellationToken)
    {
        try
        {
            await TryReadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The operation is already failing with cancellation.
        }
        catch (Exception)
        {
            // TryReadAsync already published ReadFailed when the read itself failed.
        }
    }

    private async Task<(ProxySnapshot Snapshot, bool Accepted)> TryReadAsync(
        CancellationToken cancellationToken)
    {
        var readId = Interlocked.Increment(ref _readSequence);
        ProxySnapshot snapshot;
        try
        {
            snapshot = await _systemProxy.ReadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException ||
                                          !cancellationToken.IsCancellationRequested)
        {
            PublishReadFailure(readId, exception);
            throw;
        }

        var accepted = PublishSnapshot(readId, snapshot);
        return (snapshot, accepted);
    }

    private bool PublishSnapshot(long readId, ProxySnapshot snapshot)
    {
        lock (_sync)
        {
            if (readId <= _publishedRead)
            {
                return false;
            }

            _publishedRead = readId;
            TrackObservationLocked(snapshot);
            _lastPublishedSnapshot = snapshot;

            // Raised while ordered so a stale concurrent read can never publish
            // after a newer state, and so failures and states stay ordered.
            SnapshotChanged?.Invoke(snapshot);
            return true;
        }
    }

    private void PublishReadFailure(long readId, Exception exception)
    {
        lock (_sync)
        {
            if (readId <= _publishedRead)
            {
                return;
            }

            _publishedRead = readId;
            _lastPublishedFailure = exception;
            ReadFailed?.Invoke(exception);
        }
    }

    private void TrackObservationLocked(ProxySnapshot snapshot)
    {
        var changed = _lastPublishedSnapshot is not null &&
            (_lastPublishedSnapshot.Enabled != snapshot.Enabled ||
             !string.Equals(_lastPublishedSnapshot.Server, snapshot.Server, StringComparison.Ordinal));

        if (changed || !snapshot.Enabled)
        {
            // Any real observed change, including an external server switch,
            // invalidates the handled difference. Returning to a previously kept
            // address later must prompt again instead of matching stale dedup.
            _handledDifference = null;
        }
        else
        {
            // A disabled period ends the previous continuous enabled period, so
            // re-enabling asks again even for the same address.
            if (_lastObservedEnabled != true)
            {
                _handledDifference = null;
            }

            if (_savedEndpoint is not null &&
                ProxyServerComparer.AreEquivalent(_savedEndpoint.ServerAddress, snapshot.Server))
            {
                _handledDifference = null;
            }
        }

        _lastObservedEnabled = snapshot.Enabled;

        if (changed)
        {
            _revision++;
        }
    }

    private void NoteEndpoint(ProxyEndpoint endpoint)
    {
        bool changed;
        PromptSession? active;
        lock (_sync)
        {
            if (_savedEndpoint is not null &&
                string.Equals(_savedEndpoint.HttpUri, endpoint.HttpUri, StringComparison.Ordinal))
            {
                return;
            }

            _savedEndpoint = endpoint;
            _revision++;
            _handledDifference = null;
            _pendingKeptDifference = null;
            changed = true;
            active = _activePrompt;
        }

        if (changed)
        {
            // A saved-address change invalidates the old decision immediately.
            active?.Invalidate();
        }
    }

    private void RecordHandled(ProxyEndpoint endpoint, string observedServer)
    {
        lock (_sync)
        {
            if (_disposed || _exiting || _exitSucceeded)
            {
                return;
            }

            if (_savedEndpoint is null ||
                !string.Equals(_savedEndpoint.ServerAddress, endpoint.ServerAddress, StringComparison.Ordinal))
            {
                return;
            }

            _handledDifference = (endpoint.ServerAddress, observedServer);
        }
    }

    private void SetPendingKeptDifference(ProxyEndpoint endpoint, string observedServer)
    {
        lock (_sync)
        {
            if (_disposed || _exiting || _exitSucceeded)
            {
                return;
            }

            _pendingKeptDifference = (endpoint.ServerAddress, observedServer);
        }
    }

    private void ClearPendingKeptDifference(ProxyEndpoint endpoint, string observedServer)
    {
        lock (_sync)
        {
            if (_pendingKeptDifference is { } pending &&
                string.Equals(pending.SavedServer, endpoint.ServerAddress, StringComparison.Ordinal) &&
                string.Equals(pending.ObservedServer, observedServer, StringComparison.Ordinal))
            {
                _pendingKeptDifference = null;
            }
        }
    }

    private bool IsHandledLocked(ProxyEndpoint endpoint, string observedServer) =>
        _handledDifference is { } handled &&
        string.Equals(handled.SavedServer, endpoint.ServerAddress, StringComparison.Ordinal) &&
        string.Equals(handled.ObservedServer, observedServer, StringComparison.Ordinal);

    private bool IsPendingKeptLocked(ProxyEndpoint endpoint, string observedServer) =>
        _pendingKeptDifference is { } pending &&
        string.Equals(pending.SavedServer, endpoint.ServerAddress, StringComparison.Ordinal) &&
        string.Equals(pending.ObservedServer, observedServer, StringComparison.Ordinal);

    private bool HasMatchingActivePromptLocked(ProxyEndpoint endpoint, ProxySnapshot snapshot) =>
        _activePrompt is { } active &&
        !active.Invalidated &&
        !active.EnableAfterChoice &&
        string.Equals(active.DesiredServer, endpoint.ServerAddress, StringComparison.Ordinal) &&
        active.MatchesObservation(snapshot);

    private void InvalidatePromptIfObservationChanged(ProxySnapshot snapshot)
    {
        PromptSession? active;
        lock (_sync)
        {
            active = _activePrompt;
            if (active is null || active.MatchesObservation(snapshot))
            {
                return;
            }
        }

        active.Invalidate();
    }

    private void OnMonitorChanged(object? sender, EventArgs e)
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }
        }

        // The refresh reads the registry without waiting for the write gate. The
        // pending window is invalidated by that read only when the observation
        // actually changed, so a no-change fallback tick keeps the prompt open.
        ScheduleMonitorRefresh();
    }

    private void ScheduleMonitorRefresh(bool defer = false)
    {
        ProxyEndpoint? endpoint;
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            endpoint = _savedEndpoint;
        }

        if (endpoint is null)
        {
            return;
        }

        var task = defer
            ? Task.Run(() => MonitorRefreshAsync(endpoint))
            : MonitorRefreshAsync(endpoint);
        lock (_sync)
        {
            _monitorRefresh = task;
        }
    }

    private async Task MonitorRefreshAsync(ProxyEndpoint endpoint)
    {
        try
        {
            await RefreshCoreAsync(endpoint, CancellationToken.None).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Shutdown or superseded work; the next refresh reports current state.
        }
        catch (Exception exception)
        {
            bool publishedAsReadFailure;
            lock (_sync)
            {
                publishedAsReadFailure = ReferenceEquals(_lastPublishedFailure, exception);
            }

            if (!publishedAsReadFailure)
            {
                OperationFailed?.Invoke(exception);
            }
        }
    }

    private void ThrowIfDisposed()
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
        }
    }

    private void ThrowIfExiting()
    {
        lock (_sync)
        {
            if (_exiting || _exitSucceeded)
            {
                throw new InvalidOperationException("The system proxy coordinator is exiting.");
            }
        }
    }

    private static void ReleaseGate(SemaphoreSlim gate)
    {
        try
        {
            gate.Release();
        }
        catch (ObjectDisposedException)
        {
            // Shutdown disposed the gate while this operation was completing.
        }
    }

    private sealed class PromptSession : IDisposable
    {
        private readonly CancellationTokenSource _cancellation = new();
        private int _invalidated;

        public PromptSession(ProxySnapshot observed, string desiredServer, bool enableAfterChoice)
        {
            Observed = observed;
            DesiredServer = desiredServer;
            EnableAfterChoice = enableAfterChoice;
        }

        public ProxySnapshot Observed { get; }

        public string DesiredServer { get; }

        public bool EnableAfterChoice { get; }

        public bool Invalidated => Volatile.Read(ref _invalidated) != 0;

        public CancellationToken Token => _cancellation.Token;

        public bool MatchesObservation(ProxySnapshot snapshot) =>
            Observed.Enabled == snapshot.Enabled &&
            string.Equals(Observed.Server, snapshot.Server, StringComparison.Ordinal);

        public void Invalidate()
        {
            Volatile.Write(ref _invalidated, 1);
            Cancel();
        }

        public void Cancel()
        {
            try
            {
                _cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The prompt already completed and was disposed.
            }
        }

        public void Dispose() => _cancellation.Dispose();
    }
}
