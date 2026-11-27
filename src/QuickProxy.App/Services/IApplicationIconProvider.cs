namespace QuickProxy.App.Services;

/// <summary>
/// Supplies a program's own icon so a configured row is recognisable by sight
/// rather than only by name.
/// </summary>
/// <remarks>
/// Kept as an abstraction for two reasons: icon extraction calls Windows shell
/// APIs, which the ViewModel must not depend on directly, and it lets tests drive
/// the "no icon available" path without a real executable. The returned value is
/// deliberately typed as <see cref="object"/> so this contract stays free of WPF
/// imaging types, matching how the Model layer avoids UI framework references.
/// </remarks>
public interface IApplicationIconProvider
{
    /// <summary>
    /// Returns the icon for the given executable, or <see langword="null"/> when
    /// the file has none or cannot be read. Implementations must not throw for an
    /// unreadable path: a missing icon is a normal, expected state.
    /// </summary>
    object? GetIcon(string executablePath);
}
