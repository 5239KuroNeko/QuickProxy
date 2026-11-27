using System.Diagnostics;
using System.IO;

namespace QuickProxy.App.Services;

/// <summary>
/// Resolves the running build's product version for the settings shell.
/// </summary>
/// <remarks>
/// Prefers the EXE's <see cref="FileVersionInfo.ProductVersion"/> so portable and
/// MSIX builds show the same number Explorer shows. A source-revision suffix
/// (the '+githash' InformationalVersion append) is stripped so the UI stays a
/// short, comparable label.
/// </remarks>
public static class ApplicationVersion
{
    public static string Current { get; } = Read();

    private static string Read()
    {
        try
        {
            var path = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(path))
            {
                var info = FileVersionInfo.GetVersionInfo(path);
                if (TryNormalize(info.ProductVersion, out var product))
                {
                    return product;
                }

                if (TryNormalize(info.FileVersion, out var file))
                {
                    return file;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Fall through to the assembly identity.
        }

        var version = typeof(ApplicationVersion).Assembly.GetName().Version;
        return version is null
            ? "0.0.0"
            : $"{version.Major}.{version.Minor}.{Math.Max(version.Build, 0)}";
    }

    private static bool TryNormalize(string? raw, out string version)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            version = string.Empty;
            return false;
        }

        var value = raw.Trim();
        var plus = value.IndexOf('+', StringComparison.Ordinal);
        if (plus >= 0)
        {
            value = value[..plus];
        }

        version = value;
        return version.Length > 0;
    }
}
