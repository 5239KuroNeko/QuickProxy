using System.IO;
using System.Windows;
using UiResources = QuickProxy.App.Properties.Resources;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using OpenFolderDialog = Microsoft.Win32.OpenFolderDialog;

namespace QuickProxy.App.Services;

/// <summary>WPF file/folder pickers; user-visible windows only, no environment changes.</summary>
public sealed class WpfFilePickerService : IFilePickerService
{
    public string? PickExecutable(string? initialPath, Window? owner = null)
    {
        var dialog = new OpenFileDialog
        {
            Title = UiResources.DialogSelectExecutableTitle,
            Filter = UiResources.DialogExecutableFilter,
            CheckFileExists = true,
            Multiselect = false,
        };
        ApplyInitialLocation(dialog, initialPath);

        var accepted = owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
        return accepted == true ? dialog.FileName : null;
    }

    public string? PickFolder(string? initialPath, Window? owner = null)
    {
        var dialog = new OpenFolderDialog
        {
            Title = UiResources.DialogSelectFolderTitle,
            Multiselect = false,
        };
        if (!string.IsNullOrWhiteSpace(initialPath) && Directory.Exists(initialPath))
        {
            dialog.InitialDirectory = initialPath;
        }

        var accepted = owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
        return accepted == true ? dialog.FolderName : null;
    }

    private static void ApplyInitialLocation(OpenFileDialog dialog, string? initialPath)
    {
        if (string.IsNullOrWhiteSpace(initialPath))
        {
            return;
        }

        var directory = Path.GetDirectoryName(initialPath);
        if (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
        {
            dialog.InitialDirectory = directory;
        }

        if (File.Exists(initialPath))
        {
            dialog.FileName = Path.GetFileName(initialPath);
        }
    }
}
