namespace QuickProxy.Core.Contracts;

/// <summary>
/// Minimal filesystem abstraction for existence checks that the UI layer needs to
/// answer "will this command actually work" questions.
/// </summary>
/// <remarks>
/// File-system reads belong in the platform layer, not the ViewModel. Injecting
/// this keeps <see cref="ViewModels.AppEntryEditor"/> free of <c>System.IO</c>
/// calls and lets tests simulate both "file found" and "path invalid" states
/// without touching disk.
/// </remarks>
public interface IFileSystem
{
    /// <summary>Returns true when the given path points to an existing file.</summary>
    bool FileExists(string path);
}
