using System.Globalization;

namespace QuickProxy.Windows.Proxy;

/// <summary>
/// The registry representation of a value. ProxyEnable may be stored externally as
/// DWORD, QWORD or string, so the exact kind is kept instead of normalizing to bool.
/// </summary>
internal enum InternetSettingsValueKind
{
    None,
    DWord,
    QWord,
    String,
    ExpandString,
}

/// <summary>
/// Exact raw registry value, including absence. Rollback compares the raw
/// representation this tool wrote and restores the previous representation
/// faithfully, never treating an external same-valued value of another kind as its
/// own write.
/// </summary>
internal readonly record struct RegistryEntry(
    bool Exists,
    InternetSettingsValueKind Kind,
    object? Value)
{
    public static RegistryEntry Missing => new(false, InternetSettingsValueKind.None, null);

    public static RegistryEntry FromDWord(int value) =>
        new(true, InternetSettingsValueKind.DWord, value);

    public static RegistryEntry FromQWord(long value) =>
        new(true, InternetSettingsValueKind.QWord, value);

    public static RegistryEntry FromString(string value) =>
        new(true, InternetSettingsValueKind.String, value);

    public static RegistryEntry FromExpandString(string value) =>
        new(true, InternetSettingsValueKind.ExpandString, value);

    public bool TryGetBoolean(out bool value)
    {
        switch (Kind)
        {
            case InternetSettingsValueKind.DWord when Value is int dword:
                value = dword != 0;
                return true;
            case InternetSettingsValueKind.QWord when Value is long qword:
                value = qword != 0;
                return true;
            case InternetSettingsValueKind.String when Value is string text &&
                int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed):
                value = parsed != 0;
                return true;
            default:
                value = false;
                return false;
        }
    }

    public bool TryGetString(out string? value)
    {
        if ((Kind == InternetSettingsValueKind.String ||
             Kind == InternetSettingsValueKind.ExpandString) &&
            Value is string text)
        {
            value = text;
            return true;
        }

        value = null;
        return false;
    }
}

/// <summary>
/// Adapter over the two current-user Internet Settings values this tool manages.
/// Implementations must not touch ProxyOverride, WinHTTP or PAC settings.
/// </summary>
internal interface IInternetSettingsRegistry
{
    RegistryEntry ReadProxyEnable();

    RegistryEntry ReadProxyServer();

    /// <summary>
    /// Read-only PAC/auto-detect presence used for the manual-toggle warning.
    /// </summary>
    bool ReadHasAutoConfiguration();

    void WriteProxyEnable(bool enabled);

    void WriteProxyServer(string server);

    /// <summary>
    /// Restore an exact raw representation previously returned by a read.
    /// </summary>
    void WriteProxyEnableRaw(RegistryEntry value);

    /// <summary>
    /// Restore an exact raw representation previously returned by a read.
    /// </summary>
    void WriteProxyServerRaw(RegistryEntry value);

    void DeleteProxyEnable();

    void DeleteProxyServer();
}
