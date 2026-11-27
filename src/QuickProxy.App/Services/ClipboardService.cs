using System.Windows;

namespace QuickProxy.App.Services;

public sealed class ClipboardService : IClipboardService
{
    public void SetText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        System.Windows.Clipboard.SetText(text);
    }
}
