using System.ComponentModel;
using System.Runtime.InteropServices;
using QuickProxy.Core.Proxy;

namespace QuickProxy.Windows.Proxy;

/// <summary>
/// Tells WinINet that Internet Settings changed and forces the settings refresh,
/// matching the notification behavior of the Windows proxy settings UI.
/// </summary>
internal sealed class WinInetSettingsNotifier : IWinInetSettingsNotifier
{
    private const int InternetOptionRefresh = 37;
    private const int InternetOptionSettingsChanged = 39;

    public void NotifyChanged()
    {
        var settingsChanged = InternetSetOption(
            IntPtr.Zero,
            InternetOptionSettingsChanged,
            IntPtr.Zero,
            0);
        var settingsError = Marshal.GetLastWin32Error();

        var refreshed = InternetSetOption(
            IntPtr.Zero,
            InternetOptionRefresh,
            IntPtr.Zero,
            0);
        var refreshError = Marshal.GetLastWin32Error();

        if (!settingsChanged)
        {
            throw new SystemProxyException(
                "WinINet rejected the settings-changed notification.",
                new Win32Exception(settingsError));
        }

        if (!refreshed)
        {
            throw new SystemProxyException(
                "WinINet rejected the settings refresh notification.",
                new Win32Exception(refreshError));
        }
    }

    [DllImport("wininet.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool InternetSetOption(
        IntPtr hInternet,
        int dwOption,
        IntPtr lpBuffer,
        int dwBufferLength);
}
