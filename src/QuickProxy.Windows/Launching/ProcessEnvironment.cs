using System.Text;

namespace QuickProxy.Windows.Launching;

internal static class ProcessEnvironment
{
    public static Dictionary<string, string?> Merge(
        IEnumerable<KeyValuePair<string, string?>> inherited,
        IReadOnlyDictionary<string, string> overrides)
    {
        var merged = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in inherited)
        {
            merged[pair.Key] = pair.Value;
        }

        foreach (var pair in overrides)
        {
            merged[pair.Key] = pair.Value;
        }

        return merged;
    }

    /// <summary>
    /// Serializes a Windows environment block: sorted, NUL-separated entries and
    /// an extra terminating NUL. Overrides are applied by <see cref="Merge"/>.
    /// </summary>
    public static string ToBlock(IReadOnlyDictionary<string, string?> environment)
    {
        var builder = new StringBuilder();
        foreach (var pair in environment.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
        {
            builder.Append(pair.Key).Append('=').Append(pair.Value ?? string.Empty).Append('\0');
        }

        builder.Append('\0');
        return builder.ToString();
    }
}
