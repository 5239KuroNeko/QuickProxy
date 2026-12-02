using System.IO;
using System.Text;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Services;

/// <summary>
/// Creates Desktop / Start Menu shortcuts that invoke
/// <c>QuickProxy.App.exe --launch-app={id}</c> with the target program's icon.
/// </summary>
public sealed class WindowsAppShortcutService : IAppShortcutService
{
    public const string NameSuffix = " (quickproxy)";
    public const string StartMenuFolderName = "QuickProxy";

    private readonly Func<string> _quickProxyPath;
    private readonly Func<Environment.SpecialFolder, string> _specialFolder;
    private readonly Action<string> _ensureDirectory;
    private readonly Action<string, string, string, string?, string?> _writeShortcut;

    public WindowsAppShortcutService()
        : this(
            () => Environment.ProcessPath
                ?? throw new InvalidOperationException("QuickProxy process path is unavailable."),
            Environment.GetFolderPath,
            path => Directory.CreateDirectory(path),
            (path, target, args, working, icon) =>
                ShellLinkWriter.Write(path, target, args, working, icon))
    {
    }

    /// <summary>Test seam.</summary>
    internal WindowsAppShortcutService(
        Func<string> quickProxyPath,
        Func<Environment.SpecialFolder, string> specialFolder,
        Action<string> ensureDirectory,
        Action<string, string, string, string?, string?> writeShortcut)
    {
        _quickProxyPath = quickProxyPath;
        _specialFolder = specialFolder;
        _ensureDirectory = ensureDirectory;
        _writeShortcut = writeShortcut;
    }

    public string Create(AppEntry entry, AppShortcutLocation location)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var directory = location switch
        {
            AppShortcutLocation.Desktop => _specialFolder(Environment.SpecialFolder.DesktopDirectory),
            AppShortcutLocation.StartMenu => Path.Combine(
                _specialFolder(Environment.SpecialFolder.ApplicationData),
                @"Microsoft\Windows\Start Menu\Programs",
                StartMenuFolderName),
            _ => throw new ArgumentOutOfRangeException(nameof(location)),
        };

        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new InvalidOperationException($"Special folder for {location} is unavailable.");
        }

        _ensureDirectory(directory);

        var fileName = BuildFileName(entry.Name);
        var shortcutPath = Path.Combine(directory, fileName);
        var target = _quickProxyPath();
        var arguments = $"--launch-app={entry.Id:D}";
        var icon = string.IsNullOrWhiteSpace(entry.ExecutablePath) ? null : entry.ExecutablePath;

        _writeShortcut(shortcutPath, target, arguments, Path.GetDirectoryName(target), icon);
        return shortcutPath;
    }

    /// <summary>Builds <c>{Name} (quickproxy).lnk</c> with illegal filename chars removed.</summary>
    public static string BuildFileName(string applicationName)
    {
        var stem = string.IsNullOrWhiteSpace(applicationName) ? "App" : applicationName.Trim();
        var invalid = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(stem.Length);
        foreach (var ch in stem)
        {
            if (Array.IndexOf(invalid, ch) < 0)
            {
                builder.Append(ch);
            }
        }

        var cleaned = builder.ToString().Trim();
        if (cleaned.Length == 0)
        {
            cleaned = "App";
        }

        return cleaned + NameSuffix + ".lnk";
    }
}
