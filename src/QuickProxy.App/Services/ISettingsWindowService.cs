using QuickProxy.App.ViewModels;

namespace QuickProxy.App.Services;

public interface ISettingsWindowService
{
    void ShowSettings(SettingsViewModel viewModel);

    /// <summary>Shows the shell directly on a specific task page.</summary>
    void ShowSettings(SettingsViewModel viewModel, SettingsPage page);

    /// <summary>Allows the settings window to close during verified application shutdown.</summary>
    void PrepareForShutdown();
}
