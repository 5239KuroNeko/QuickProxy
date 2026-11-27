using Microsoft.Win32;
using QuickProxy.Core.Proxy;

namespace QuickProxy.Windows.Proxy;

/// <summary>
/// Real current-user Internet Settings adapter. Only ProxyEnable and ProxyServer
/// are written; AutoConfigURL/AutoDetect are read for status reporting only.
/// Values are read and restored as an exact kind plus raw value so rollback cannot
/// mistake an external QWORD/string for this tool's DWORD write.
/// </summary>
internal sealed class RegistryInternetSettingsRegistry : IInternetSettingsRegistry
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
    private const string ProxyEnableName = "ProxyEnable";
    private const string ProxyServerName = "ProxyServer";
    private const string AutoConfigUrlName = "AutoConfigURL";
    private const string AutoDetectName = "AutoDetect";

    public RegistryEntry ReadProxyEnable()
    {
        using var key = OpenRead();
        return key is null ? RegistryEntry.Missing : ReadEntry(key, ProxyEnableName);
    }

    public RegistryEntry ReadProxyServer()
    {
        using var key = OpenRead();
        return key is null ? RegistryEntry.Missing : ReadEntry(key, ProxyServerName);
    }

    public bool ReadHasAutoConfiguration()
    {
        using var key = OpenRead();
        if (key is null)
        {
            return false;
        }

        var autoDetect = ReadEntry(key, AutoDetectName);
        var autoConfigUrl = ReadEntry(key, AutoConfigUrlName);
        return (autoDetect.TryGetBoolean(out var enabled) && enabled) ||
            (autoConfigUrl.TryGetString(out var url) && !string.IsNullOrEmpty(url));
    }

    public void WriteProxyEnable(bool enabled)
    {
        using var key = OpenWritable();
        key.SetValue(ProxyEnableName, enabled ? 1 : 0, RegistryValueKind.DWord);
    }

    public void WriteProxyServer(string server)
    {
        using var key = OpenWritable();
        key.SetValue(ProxyServerName, server, RegistryValueKind.String);
    }

    public void WriteProxyEnableRaw(RegistryEntry value) =>
        WriteRaw(ProxyEnableName, value);

    public void WriteProxyServerRaw(RegistryEntry value) =>
        WriteRaw(ProxyServerName, value);

    public void DeleteProxyEnable()
    {
        using var key = OpenWritable();
        key.DeleteValue(ProxyEnableName, throwOnMissingValue: false);
    }

    public void DeleteProxyServer()
    {
        using var key = OpenWritable();
        key.DeleteValue(ProxyServerName, throwOnMissingValue: false);
    }

    private static RegistryEntry ReadEntry(RegistryKey key, string name)
    {
        var value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        return value switch
        {
            null => RegistryEntry.Missing,
            int dword => RegistryEntry.FromDWord(dword),
            long qword => RegistryEntry.FromQWord(qword),
            string text when key.GetValueKind(name) == RegistryValueKind.ExpandString =>
                RegistryEntry.FromExpandString(text),
            string text => RegistryEntry.FromString(text),
            _ => throw new SystemProxyException(
                $"'{name}' has an unsupported registry value type."),
        };
    }

    private static void WriteRaw(string name, RegistryEntry value)
    {
        using var key = OpenWritable();
        if (!value.Exists)
        {
            key.DeleteValue(name, throwOnMissingValue: false);
            return;
        }

        switch (value.Kind)
        {
            case InternetSettingsValueKind.DWord when value.Value is int dword:
                key.SetValue(name, dword, RegistryValueKind.DWord);
                return;
            case InternetSettingsValueKind.QWord when value.Value is long qword:
                key.SetValue(name, qword, RegistryValueKind.QWord);
                return;
            case InternetSettingsValueKind.String when value.Value is string text:
                key.SetValue(name, text, RegistryValueKind.String);
                return;
            case InternetSettingsValueKind.ExpandString when value.Value is string text:
                key.SetValue(name, text, RegistryValueKind.ExpandString);
                return;
            default:
                throw new SystemProxyException(
                    $"'{name}' has an unsupported registry value representation.");
        }
    }

    private static RegistryKey? OpenRead() =>
        Registry.CurrentUser.OpenSubKey(KeyPath, writable: false);

    private static RegistryKey OpenWritable() =>
        Registry.CurrentUser.CreateSubKey(KeyPath, writable: true)
        ?? throw new SystemProxyException("Could not open the current user Internet Settings key.");
}
