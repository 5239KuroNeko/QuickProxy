using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace QuickProxy.App.Services;

/// <summary>
/// Resolves .lnk shortcuts through IShellLink and accepts plain .exe paths.
/// Stored configuration always keeps the resolved .exe — never the .lnk itself.
/// </summary>
public sealed class WindowsShortcutResolver : IShortcutResolver
{
    private const int MaxPathChars = 260;
    private const int SlrNoUi = 0x0001;

    public bool TryResolve(string path, out ResolvedLaunchTarget target)
    {
        target = default;
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var trimmed = path.Trim();
        var extension = Path.GetExtension(trimmed);

        if (extension.Equals(".exe", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(Path.GetDirectoryName(trimmed)))
            {
                return false;
            }

            target = new ResolvedLaunchTarget(
                trimmed,
                Path.GetFileNameWithoutExtension(trimmed),
                Path.GetDirectoryName(trimmed),
                string.Empty);
            return true;
        }

        if (!extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return TryResolveShortcut(trimmed, out target);
    }

    private static bool TryResolveShortcut(string shortcutPath, out ResolvedLaunchTarget target)
    {
        target = default;
        object? shellLinkObject = null;
        try
        {
            shellLinkObject = new ShellLink();
            var shellLink = (IShellLinkW)shellLinkObject;
            var persistFile = (IPersistFile)shellLinkObject;
            persistFile.Load(shortcutPath, 0);

            try
            {
                shellLink.Resolve(IntPtr.Zero, SlrNoUi);
            }
            catch (COMException)
            {
                // Relative or temporarily unavailable targets may still expose a path.
            }

            var pathBuffer = new StringBuilder(MaxPathChars);
            shellLink.GetPath(pathBuffer, pathBuffer.Capacity, IntPtr.Zero, 0);
            var executable = pathBuffer.ToString().Trim();
            if (string.IsNullOrWhiteSpace(executable) ||
                !executable.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(Path.GetDirectoryName(executable)))
            {
                return false;
            }

            var workingBuffer = new StringBuilder(MaxPathChars);
            shellLink.GetWorkingDirectory(workingBuffer, workingBuffer.Capacity);
            var workingDirectory = workingBuffer.ToString().Trim();
            if (string.IsNullOrWhiteSpace(workingDirectory))
            {
                workingDirectory = Path.GetDirectoryName(executable);
            }

            var argsBuffer = new StringBuilder(MaxPathChars);
            shellLink.GetArguments(argsBuffer, argsBuffer.Capacity);
            var arguments = argsBuffer.ToString();

            var displayName = Path.GetFileNameWithoutExtension(shortcutPath);
            if (string.IsNullOrWhiteSpace(displayName))
            {
                displayName = Path.GetFileNameWithoutExtension(executable);
            }

            target = new ResolvedLaunchTarget(
                executable,
                displayName,
                workingDirectory,
                arguments);
            return true;
        }
        catch (Exception exception) when (exception is
            COMException or
            IOException or
            UnauthorizedAccessException or
            ArgumentException or
            NotSupportedException)
        {
            return false;
        }
        finally
        {
            if (shellLinkObject is not null)
            {
                Marshal.FinalReleaseComObject(shellLinkObject);
            }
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
