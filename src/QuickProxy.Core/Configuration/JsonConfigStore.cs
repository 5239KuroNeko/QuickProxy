using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using QuickProxy.Core.Contracts;

namespace QuickProxy.Core.Configuration;

/// <summary>
/// Portable JSON configuration store rooted at the program directory.
/// The document is written to a temporary file in the same directory and then
/// atomically swapped into place; the previous valid document is kept as
/// <c>quickproxy.json.bak</c>.
/// </summary>
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "SemaphoreSlim owns no unmanaged wait handle unless AvailableWaitHandle is used; the store lives for the application lifetime.")]
public sealed class JsonConfigStore : IConfigStore
{
    private const int CurrentSchemaVersion = 1;
    private const string FileName = "quickproxy.json";
    private const string BackupFileName = "quickproxy.json.bak";
    private const string TemporaryFileName = "quickproxy.json.tmp";
    private const string PreservedFileName = "quickproxy.json.corrupt";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _configDirectory;
    private readonly IFileOperations _files;

    // Serializes complete read/modify/write operations. Load is included so a
    // reader never observes a mutation window. Private helpers must not acquire
    // this gate to avoid nested-lock deadlocks.
    private readonly SemaphoreSlim _gate = new(1, 1);

    public JsonConfigStore()
        : this(AppContext.BaseDirectory, new PhysicalFileOperations())
    {
    }

    public JsonConfigStore(string configDirectory)
        : this(configDirectory, new PhysicalFileOperations())
    {
    }

    public JsonConfigStore(string configDirectory, IFileOperations files)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configDirectory);
        ArgumentNullException.ThrowIfNull(files);

        _configDirectory = configDirectory;
        _files = files;
    }

    private string ConfigPath => Path.Combine(_configDirectory, FileName);

    private string BackupPath => Path.Combine(_configDirectory, BackupFileName);

    private string TemporaryPath => Path.Combine(_configDirectory, TemporaryFileName);

    public async Task<AppConfig> LoadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var json = await ReadCurrentDocumentAsync(cancellationToken).ConfigureAwait(false);
            return json is null ? AppConfig.Default : ParseDocument(json);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(AppConfig config, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(config);
        cancellationToken.ThrowIfCancellationRequested();

        if (config.SchemaVersion != CurrentSchemaVersion)
        {
            throw config.SchemaVersion > CurrentSchemaVersion
                ? new ConfigurationException(
                    ConfigurationErrorKind.UnsupportedVersion,
                    $"schemaVersion {config.SchemaVersion} cannot be written by this version.")
                : new ConfigurationException(
                    ConfigurationErrorKind.Corrupt,
                    $"schemaVersion {config.SchemaVersion} is invalid.");
        }

        var proxyAddress = ParseProxyAddressForSave(config.ProxyAddress);
        var noProxy = string.IsNullOrWhiteSpace(config.NoProxy) ? AppConfig.DefaultNoProxy : config.NoProxy.Trim();
        var applications = ValidateApplicationsForSave(config.Applications);
        var json = SerializeDocument(proxyAddress, noProxy, applications, config.Language, config.AutoStart, config.AutoStartDelay, config.Theme);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await WriteAtomicAsync(json, createBackup: true, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<AppConfig> RestoreBackupAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var backupJson = await ReadBackupDocumentAsync(cancellationToken).ConfigureAwait(false);
            if (backupJson is null)
            {
                throw new ConfigurationException(
                    ConfigurationErrorKind.BackupUnavailable,
                    "No configuration backup is available.");
            }

            // Validate the backup before touching the current document.
            var restored = ParseDocument(backupJson);

            PreserveCurrent(cancellationToken);
            await WriteAtomicAsync(backupJson, createBackup: false, cancellationToken).ConfigureAwait(false);

            return restored;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<AppConfig> ResetAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            PreserveCurrent(cancellationToken);
            var json = SerializeDocument(
                AppConfig.Default.ProxyAddress,
                AppConfig.Default.NoProxy,
                AppConfig.Default.Applications,
                AppConfig.Default.Language,
                AppConfig.Default.AutoStart,
                AppConfig.Default.AutoStartDelay,
                AppConfig.Default.Theme);
            await WriteAtomicAsync(json, createBackup: false, cancellationToken).ConfigureAwait(false);

            return AppConfig.Default;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<string?> ReadCurrentDocumentAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _files.ReadAllTextAsync(ConfigPath, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            // First launch, or a missing parent directory: normal default,
            // never write implicitly.
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ConfigurationException(
                ConfigurationErrorKind.Unreadable,
                $"Could not read '{FileName}'.",
                exception);
        }
    }

    private async Task<string?> ReadBackupDocumentAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _files.ReadAllTextAsync(BackupPath, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ConfigurationException(
                ConfigurationErrorKind.Unreadable,
                "Could not read the configuration backup.",
                exception);
        }
    }

    private static AppConfig ParseDocument(string json)
    {
        ConfigDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<ConfigDocument>(json, SerializerOptions);
        }
        catch (JsonException exception)
        {
            throw new ConfigurationException(
                ConfigurationErrorKind.Corrupt,
                $"'{FileName}' is not valid configuration JSON.",
                exception);
        }

        if (document is null)
        {
            throw Corrupt("Configuration document is empty.");
        }

        if (document.SchemaVersion is null)
        {
            throw Corrupt("Configuration is missing schemaVersion.");
        }

        if (document.SchemaVersion.Value != CurrentSchemaVersion)
        {
            throw document.SchemaVersion.Value > CurrentSchemaVersion
                ? new ConfigurationException(
                    ConfigurationErrorKind.UnsupportedVersion,
                    $"schemaVersion {document.SchemaVersion.Value} is not supported.")
                : Corrupt($"schemaVersion {document.SchemaVersion.Value} is invalid.");
        }

        if (string.IsNullOrWhiteSpace(document.ProxyAddress))
        {
            throw Corrupt("Configuration is missing proxyAddress.");
        }

        if (document.Applications is null)
        {
            throw Corrupt("Configuration is missing applications.");
        }

        ProxyEndpoint endpoint;
        try
        {
            endpoint = ProxyEndpoint.Parse(document.ProxyAddress);
        }
        catch (FormatException exception)
        {
            throw new ConfigurationException(
                ConfigurationErrorKind.Corrupt,
                "Configuration proxyAddress is invalid.",
                exception);
        }

        var noProxy = string.IsNullOrWhiteSpace(document.NoProxy)
            ? AppConfig.DefaultNoProxy
            : document.NoProxy.Trim();

        var applications = new List<AppEntry>(document.Applications.Count);
        var ids = new HashSet<Guid>();

        foreach (var application in document.Applications)
        {
            if (application is null)
            {
                throw Corrupt("Configuration contains an empty application entry.");
            }

            if (application.Id is null || application.Id.Value == Guid.Empty)
            {
                throw Corrupt("Configuration application is missing a usable id.");
            }

            if (!ids.Add(application.Id.Value))
            {
                throw Corrupt("Configuration contains duplicate application ids.");
            }

            if (string.IsNullOrWhiteSpace(application.Name))
            {
                throw Corrupt("Configuration application is missing a name.");
            }

            if (string.IsNullOrWhiteSpace(application.ExecutablePath))
            {
                throw Corrupt("Configuration application is missing an executable path.");
            }

            applications.Add(new AppEntry(
                application.Id.Value,
                application.Name,
                application.ExecutablePath,
                application.Arguments,
                application.WorkingDirectory,
                application.InjectProxyServer ?? false));
        }

        // Missing or unknown language means follow-system; it never blocks a load.
        var language = AppConfig.SupportedLanguages.Contains(document.Language, StringComparer.Ordinal)
            ? document.Language
            : null;

        var autoStart = document.AutoStart ?? false;
        var autoStartDelay = document.AutoStartDelay ?? AppConfig.DefaultAutoStartDelay;
        var theme = ParseTheme(document.Theme);

        return new AppConfig(CurrentSchemaVersion, endpoint.HttpUri, applications, noProxy, language, autoStart, autoStartDelay, theme);
    }

    /// <summary>
    /// Theme is stored as a stable lowercase token rather than a numeric enum, so
    /// reordering the enum can never silently change a saved preference. An
    /// unknown or missing token falls back to follow-system without failing the
    /// load; a theme is never a reason to reject someone's configuration.
    /// </summary>
    private static string ThemeToString(WindowThemePreference theme) => theme switch
    {
        WindowThemePreference.Light => "light",
        WindowThemePreference.Dark => "dark",
        _ => "system",
    };

    private static WindowThemePreference ParseTheme(string? theme) => theme?.Trim().ToLowerInvariant() switch
    {
        "light" => WindowThemePreference.Light,
        "dark" => WindowThemePreference.Dark,
        _ => WindowThemePreference.System,
    };

    private static string ParseProxyAddressForSave(string proxyAddress)
    {
        try
        {
            return ProxyEndpoint.Parse(proxyAddress).HttpUri;
        }
        catch (FormatException exception)
        {
            throw new ConfigurationException(
                ConfigurationErrorKind.Corrupt,
                "Cannot save an invalid proxy address.",
                exception);
        }
    }

    private static IReadOnlyList<AppEntry> ValidateApplicationsForSave(IReadOnlyList<AppEntry> applications)
    {
        var ids = new HashSet<Guid>();
        foreach (var application in applications)
        {
            if (application is null)
            {
                throw Corrupt("Cannot save an empty application entry.");
            }

            if (application.Id == Guid.Empty)
            {
                throw Corrupt("Cannot save an application without an id.");
            }

            if (!ids.Add(application.Id))
            {
                throw Corrupt("Cannot save duplicate application ids.");
            }

            if (string.IsNullOrWhiteSpace(application.Name))
            {
                throw Corrupt("Cannot save an application without a name.");
            }

            if (string.IsNullOrWhiteSpace(application.ExecutablePath))
            {
                throw Corrupt("Cannot save an application without an executable path.");
            }
        }

        return applications;
    }

    private static string SerializeDocument(
        string proxyAddress,
        string noProxy,
        IReadOnlyList<AppEntry> applications,
        string? language,
        bool autoStart,
        int autoStartDelay,
        WindowThemePreference theme)
    {
        var document = new ConfigDocument
        {
            SchemaVersion = CurrentSchemaVersion,
            ProxyAddress = proxyAddress,
            NoProxy = noProxy,
            Language = language,
            AutoStart = autoStart,
            AutoStartDelay = autoStartDelay,
            Theme = ThemeToString(theme),
            Applications = applications
                .Select(application => new AppEntryDocument
                {
                    Id = application.Id,
                    Name = application.Name,
                    ExecutablePath = application.ExecutablePath,
                    Arguments = application.Arguments,
                    WorkingDirectory = application.WorkingDirectory,
                    InjectProxyServer = application.InjectProxyServer,
                })
                .ToList(),
        };

        return JsonSerializer.Serialize(document, SerializerOptions);
    }

    private async Task WriteAtomicAsync(string json, bool createBackup, CancellationToken cancellationToken)
    {
        var temporaryPath = TemporaryPath;
        try
        {
            await _files.WriteAllTextAsync(temporaryPath, json, cancellationToken).ConfigureAwait(false);

            if (_files.FileExists(ConfigPath))
            {
                _files.Replace(temporaryPath, ConfigPath, createBackup ? BackupPath : null);
            }
            else
            {
                _files.Move(temporaryPath, ConfigPath);
            }
        }
        catch (OperationCanceledException)
        {
            TryDeleteTemporaryFile(temporaryPath);
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TryDeleteTemporaryFile(temporaryPath);
            throw new ConfigurationException(
                ConfigurationErrorKind.Unwritable,
                $"Could not write '{FileName}'.",
                exception);
        }
    }

    private void PreserveCurrent(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var preservedPath = Path.Combine(
            _configDirectory,
            $"{PreservedFileName}.{Guid.NewGuid():N}");

        try
        {
            _files.Copy(ConfigPath, preservedPath, overwrite: false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            // No current document exists, so there is nothing to archive.
            return;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ConfigurationException(
                ConfigurationErrorKind.Unwritable,
                "Could not preserve the existing configuration before restore or reset.",
                exception);
        }
    }

    private void TryDeleteTemporaryFile(string temporaryPath)
    {
        try
        {
            if (_files.FileExists(temporaryPath))
            {
                _files.Delete(temporaryPath);
            }
        }
        catch (IOException)
        {
            // Cleanup only; the original failure is reported by the caller.
        }
        catch (UnauthorizedAccessException)
        {
            // Cleanup only; the original failure is reported by the caller.
        }
    }

    private static ConfigurationException Corrupt(string message) =>
        new(ConfigurationErrorKind.Corrupt, message);

    private sealed class ConfigDocument
    {
        public int? SchemaVersion { get; set; }

        public string? ProxyAddress { get; set; }

        public string? NoProxy { get; set; }

        public string? Language { get; set; }

        public bool? AutoStart { get; set; }

        public int? AutoStartDelay { get; set; }

        public string? Theme { get; set; }

        public List<AppEntryDocument>? Applications { get; set; }
    }

    private sealed class AppEntryDocument
    {
        public Guid? Id { get; set; }

        public string? Name { get; set; }

        public string? ExecutablePath { get; set; }

        public string? Arguments { get; set; }

        public string? WorkingDirectory { get; set; }

        public bool? InjectProxyServer { get; set; }
    }
}
