using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QuickProxy.App.Services;

/// <summary>
/// Reads the icon embedded in an executable through the Windows shell, so the
/// list shows the same image Explorer shows.
/// </summary>
/// <remarks>
/// Extraction is best-effort by design. A path can point at a file that was moved
/// or deleted since it was configured, a network share can be unavailable, or the
/// file can carry no icon at all; none of those are errors worth surfacing, so
/// every failure resolves to <see langword="null"/> and the row keeps its
/// monogram. Results are cached per path because the list re-reads the icon each
/// time a row is rebuilt.
/// </remarks>
public sealed class ExecutableIconProvider : IApplicationIconProvider
{
    private readonly Dictionary<string, object?> _cache = new(StringComparer.OrdinalIgnoreCase);

    public object? GetIcon(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return null;
        }

        var key = executablePath.Trim();
        if (_cache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var icon = Extract(key);
        _cache[key] = icon;
        return icon;
    }

    private static BitmapSource? Extract(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon is null)
            {
                return null;
            }

            var bitmap = Imaging.CreateBitmapSourceFromHIcon(
                icon.Handle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(32, 32));
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception exception) when (exception is
            IOException or
            UnauthorizedAccessException or
            ArgumentException or
            NotSupportedException or
            System.Runtime.InteropServices.ExternalException)
        {
            // A missing or unreadable icon is an expected state, not a failure:
            // the row falls back to its monogram.
            return null;
        }
    }
}
