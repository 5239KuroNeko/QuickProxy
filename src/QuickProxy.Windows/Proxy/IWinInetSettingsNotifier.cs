namespace QuickProxy.Windows.Proxy;

/// <summary>Notifies WinINet that the current user Internet Settings changed.</summary>
internal interface IWinInetSettingsNotifier
{
    void NotifyChanged();
}
