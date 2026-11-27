using QuickProxy.Core.Contracts;

namespace QuickProxy.Windows.Files;

/// <summary>Production <see cref="IFileSystem"/> backed by the real file system.</summary>
public sealed class PhysicalFileSystem : IFileSystem
{
    public bool FileExists(string path)
    {
        try
        {
            return File.Exists(path);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException or UnauthorizedAccessException)
        {
            // An invalid or inaccessible path is simply "not found" for the
            // verify-command purpose; the user then fixes the path and retries.
            return false;
        }
    }
}
