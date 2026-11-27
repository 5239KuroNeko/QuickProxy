using System.ComponentModel;
using QuickProxy.App.Views;

namespace QuickProxy.App.Services;

/// <summary>Adapts the WPF settings window to the testable window surface.</summary>
public sealed class SettingsWindowAdapter : ISettingsWindow
{
    private readonly SettingsWindow _window;
    private EventHandler<CancelEventArgs>? _closing;

    public SettingsWindowAdapter(SettingsWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        _window = window;
        _window.Closing += OnWindowClosing;
    }

    public event EventHandler<CancelEventArgs>? Closing
    {
        add => _closing += value;
        remove => _closing -= value;
    }

    public object? DataContext
    {
        get => _window.DataContext;
        set => _window.DataContext = value;
    }

    public bool IsVisible => _window.IsVisible;

    public void Show() => _window.Show();

    public void Hide() => _window.Hide();

    public void Activate() => _window.Activate();

    private void OnWindowClosing(object? sender, CancelEventArgs e) => _closing?.Invoke(this, e);
}
