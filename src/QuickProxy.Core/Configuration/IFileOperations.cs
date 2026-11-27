namespace QuickProxy.Core.Configuration;

/// <summary>Injectable file operations so configuration failure paths are testable.</summary>
public interface IFileOperations
{
    bool FileExists(string path);

    Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken);

    Task WriteAllTextAsync(string path, string contents, CancellationToken cancellationToken);

    /// <summary>Atomically replace a file, optionally keeping the previous document as a backup.</summary>
    void Replace(string sourcePath, string destinationPath, string? backupPath);

    void Move(string sourcePath, string destinationPath);

    void Copy(string sourcePath, string destinationPath, bool overwrite);

    void Delete(string path);
}
