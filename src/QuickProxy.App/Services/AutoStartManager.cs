using System.IO;
using System.Runtime.InteropServices;
using System.Text;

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
        CreateShortcut(executablePath, arguments, ShortcutPath);
    }

    /// <summary>Remove the startup shortcut if it exists.</summary>
    public void Disable()
    {
        if (File.Exists(ShortcutPath))
        {
            File.Delete(ShortcutPath);
        }
    }

    // Minimal IShellLinkW interop to avoid a dependency on IWshRuntimeLibrary.
    private static void CreateShortcut(string targetPath, string arguments, string shortcutPath)
    {
        var shellLink = (IShellLinkW)new ShellLink();
        try
        {
            shellLink.SetPath(targetPath);
            shellLink.SetArguments(arguments);
            shellLink.SetWorkingDirectory(Path.GetDirectoryName(targetPath)!);
            // Show the window normally (SW_SHOWNORMAL = 1).
            shellLink.SetShowCmd(1);

            var persistFile = (IPersistFile)shellLink;
            persistFile.Save(shortcutPath, fRemember: false);
        }
        finally
        {
            Marshal.ReleaseComObject(shellLink);
        }
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    [ClassInterface(ClassInterfaceType.None)]
    private class ShellLink
    {
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, int fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
        void Resolve(IntPtr hwnd, int fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("0000010b-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        void GetClassID(out Guid pClassID);
        [PreserveSig]
        int IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, int dwMode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string? ppszFileName);
    }
}