namespace QuickProxy.Core.Contracts;

/// <summary>
/// Portable configuration document. <see cref="ProxyAddress"/> is kept as the
/// canonical absolute HTTP URI without a trailing slash.
/// </summary>
public sealed record AppConfig
{
    public AppConfig(
        int schemaVersion,
        string proxyAddress,
        IReadOnlyList<AppEntry> applications,
        string? noProxy = null,
        string? language = null,
        bool autoStart = false,
        int autoStartDelay = 10,
        WindowThemePreference theme = WindowThemePreference.System)
    {
        ArgumentNullException.ThrowIfNull(proxyAddress);
        ArgumentNullException.ThrowIfNull(applications);

        SchemaVersion = schemaVersion;
        ProxyAddress = proxyAddress;
        Applications = applications.ToArray();
        NoProxy = string.IsNullOrWhiteSpace(noProxy) ? DefaultNoProxy : noProxy.Trim();
        Language = NormalizeLanguage(language);
        AutoStart = autoStart;
        AutoStartDelay = autoStartDelay is >= 0 and <= 300 ? autoStartDelay : 10;
        Theme = Enum.IsDefined(theme) ? theme : WindowThemePreference.System;
    }

    public int SchemaVersion { get; }

    public string ProxyAddress { get; }

    public IReadOnlyList<AppEntry> Applications { get; }

    /// <summary>
    /// Comma-separated NO_PROXY list for bypassing the proxy (e.g. "localhost,127.0.0.1,::1").
    /// </summary>
    public string NoProxy { get; }

    /// <summary>
    /// UI language code ("zh-CN", "en" or "ja"); <c>null</c> follows the system
    /// culture. Unknown codes are ignored rather than rejected.
    /// </summary>
    public string? Language { get; }

    /// <summary>Whether QuickProxy starts automatically when the user signs in.</summary>
    public bool AutoStart { get; init; }

    /// <summary>Seconds to wait before showing the tray icon after an automatic start.</summary>
    public int AutoStartDelay { get; init; }

    /// <summary>
    /// Saved window-theme preference. Persisting it keeps the redesign's theme
    /// selector honest: the choice survives a restart instead of applying only
    /// for the current session.
    /// </summary>
    public WindowThemePreference Theme { get; init; }

    public const string DefaultNoProxy = "localhost,127.0.0.1,::1";

    public const int DefaultAutoStartDelay = 10;

    /// <summary>Languages that ship with translations.</summary>
    public static IReadOnlyList<string> SupportedLanguages { get; } = ["zh-CN", "en", "ja"];

    private static string? NormalizeLanguage(string? language) =>
        SupportedLanguages.Contains(language, StringComparer.Ordinal) ? language : null;

    public static AppConfig Default { get; } = new(
        1,
        "http://127.0.0.1:7890",
        Array.Empty<AppEntry>());
}
