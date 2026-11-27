using System.ComponentModel;

namespace QuickProxy.App.Services;

/// <summary>Testable settings window surface; closing only hides the window.</summary>
public interface ISettingsWindow
{
    event EventHandler<CancelEventArgs>? Closing;

    object? DataContext { get; set; }

    bool IsVisible { get; }

    void Show();

    void Hide();

    void Activate();
}
