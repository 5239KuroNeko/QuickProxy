using System.IO;

namespace QuickProxy.App.Services;

/// <summary>
/// Manages the per-user auto-start shortcut in the Windows Startup folder.
/// A .lnk file is created or removed; no registry key and no admin rights are needed.
/// </summary>
public sealed class AutoStartManager : IAutoStartService
{
    private const string ShortcutFileName = "QuickProxy.lnk";

    /// <summary>%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup</summary>
    public static string StartupFolder =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Windows\Start Menu\Programs\Startup");

    public static string ShortcutPath => Path.Combine(StartupFolder, ShortcutFileName);

    /// <summary>Whether the QuickProxy shortcut exists in the Startup folder.</summary>
    public bool IsEnabled() => File.Exists(ShortcutPath);

    /// <summary>
    /// Create or update the startup shortcut.
    /// </summary>
    /// <param name="executablePath">Full path to QuickProxy.App.exe.</param>
    /// <param name="delaySeconds">Delay before the tray icon appears.</param>
    public void Enable(string executablePath, int delaySeconds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        Directory.CreateDirectory(StartupFolder);

        var arguments = $"--minimized --delay={delaySeconds}";
        ShellLinkWriter.Write(ShortcutPath, executablePath, arguments);
    }

    /// <summary>Remove the startup shortcut if it exists.</summary>
    public void Disable()
    {
        if (File.Exists(ShortcutPath))
        {
            File.Delete(ShortcutPath);
        }
    }
}
