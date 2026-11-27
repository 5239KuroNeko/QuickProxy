using System.Diagnostics;
using System.Text.Json;

namespace QuickProxy.Windows.Tests.Launching;

internal sealed record HelperReport(
    string[] Args,
    IReadOnlyDictionary<string, string> Environment,
    string CurrentDirectory)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static HelperReport Read(string path, TimeSpan timeout)
    {
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.Elapsed < timeout)
        {
            try
            {
                if (File.Exists(path))
                {
                    var report = JsonSerializer.Deserialize<HelperReport>(File.ReadAllText(path), Options);
                    if (report is not null)
                    {
                        return report;
                    }
                }
            }
            catch (IOException)
            {
                // The helper may still be flushing the report; retry until timeout.
            }
            catch (JsonException)
            {
                // A partial report can be observed between exists and write; retry.
            }

            Thread.Sleep(25);
        }

        throw new TimeoutException($"Launch helper report was not written to '{path}' within {timeout}.");
    }

    public string GetEnvironment(string name)
    {
        foreach (var pair in Environment)
        {
            if (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                return pair.Value;
            }
        }

        throw new InvalidOperationException($"The helper process did not report environment variable '{name}'.");
    }
}
