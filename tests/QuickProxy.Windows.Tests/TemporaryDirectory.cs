namespace QuickProxy.Windows.Tests;

internal sealed class TemporaryDirectory : IDisposable
{
    public TemporaryDirectory()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            $"quickproxy-windows-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // Best-effort cleanup; a leaked temp directory must not fail a test run.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup; a leaked temp directory must not fail a test run.
        }
    }
}
