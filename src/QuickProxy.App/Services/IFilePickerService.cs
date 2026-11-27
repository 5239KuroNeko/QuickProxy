using System.Windows;

namespace QuickProxy.App.Services;

public interface IFilePickerService
{
    string? PickExecutable(string? initialPath, Window? owner = null);

    string? PickFolder(string? initialPath, Window? owner = null);
}
