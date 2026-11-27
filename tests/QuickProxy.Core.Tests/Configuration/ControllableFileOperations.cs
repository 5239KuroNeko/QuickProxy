using QuickProxy.Core.Configuration;

namespace QuickProxy.Core.Tests.Configuration;

/// <summary>
/// In-memory <see cref="IFileOperations"/> with deterministic hooks so concurrency
/// tests can hold one operation open while starting another.
/// </summary>
internal sealed class ControllableFileOperations : IFileOperations
{
    private readonly object _sync = new();
    private readonly Dictionary<string, string> _files = new(StringComparer.Ordinal);
    private int _writeCount;
    private int _moveCount;

    /// <summary>Invoked after the document has been stored and before the atomic swap.</summary>
    public Func<string, Task>? AfterWriteAsync { get; set; }

    /// <summary>Invoked before a read is served.</summary>
    public Func<string, Task>? BeforeReadAsync { get; set; }

    /// <summary>Lets a test reproduce <see cref="File.Exists"/> hiding an access error.</summary>
    public Func<string, bool>? FileExistsOverride { get; set; }

    /// <summary>Thrown by <see cref="Copy"/> to reproduce an inaccessible current document.</summary>
    public Exception? CopyException { get; set; }

    public int WriteCount => Volatile.Read(ref _writeCount);

    public int MoveCount => Volatile.Read(ref _moveCount);

    public void Seed(string path, string contents)
    {
        lock (_sync)
        {
            _files[path] = contents;
        }
    }

    public string? Read(string path)
    {
        lock (_sync)
        {
            return _files.TryGetValue(path, out var contents) ? contents : null;
        }
    }

    public bool FileExists(string path)
    {
        var fileExistsOverride = FileExistsOverride;
        if (fileExistsOverride is not null)
        {
            return fileExistsOverride(path);
        }

        lock (_sync)
        {
            return _files.ContainsKey(path);
        }
    }

    public async Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken)
    {
        var hook = BeforeReadAsync;
        if (hook is not null)
        {
            await hook(path).ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();

        lock (_sync)
        {
            if (!_files.TryGetValue(path, out var contents))
            {
                throw new FileNotFoundException($"No such file: {path}", path);
            }

            return contents;
        }
    }

    public async Task WriteAllTextAsync(string path, string contents, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _writeCount);
        lock (_sync)
        {
            _files[path] = contents;
        }

        var hook = AfterWriteAsync;
        if (hook is not null)
        {
            await hook(path).ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    public void Replace(string sourcePath, string destinationPath, string? backupPath)
    {
        lock (_sync)
        {
            if (!_files.TryGetValue(sourcePath, out var source))
            {
                throw new FileNotFoundException($"No such file: {sourcePath}", sourcePath);
            }

            if (!_files.TryGetValue(destinationPath, out var destination))
            {
                throw new FileNotFoundException($"No such file: {destinationPath}", destinationPath);
            }

            if (backupPath is not null)
            {
                _files[backupPath] = destination;
            }

            _files[destinationPath] = source;
            _files.Remove(sourcePath);
        }
    }

    public void Move(string sourcePath, string destinationPath)
    {
        Interlocked.Increment(ref _moveCount);
        lock (_sync)
        {
            if (!_files.TryGetValue(sourcePath, out var source))
            {
                throw new FileNotFoundException($"No such file: {sourcePath}", sourcePath);
            }

            if (_files.ContainsKey(destinationPath))
            {
                throw new IOException($"Destination already exists: {destinationPath}");
            }

            _files[destinationPath] = source;
            _files.Remove(sourcePath);
        }
    }

    public void Copy(string sourcePath, string destinationPath, bool overwrite)
    {
        var copyException = CopyException;
        if (copyException is not null)
        {
            throw copyException;
        }

        lock (_sync)
        {
            if (!_files.TryGetValue(sourcePath, out var source))
            {
                throw new FileNotFoundException($"No such file: {sourcePath}", sourcePath);
            }

            if (!overwrite && _files.ContainsKey(destinationPath))
            {
                throw new IOException($"Destination already exists: {destinationPath}");
            }

            _files[destinationPath] = source;
        }
    }

    public void Delete(string path)
    {
        lock (_sync)
        {
            _files.Remove(path);
        }
    }
}
