using System.Text;
using System.Text.Json;

if (args.Length == 0)
{
    Console.Error.WriteLine("Usage: QuickProxy.LaunchHelper <report-path> [args...]");
    return 2;
}

var reportPath = args[0];
var environment = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
var variables = Environment.GetEnvironmentVariables();
foreach (var key in variables.Keys)
{
    var name = key.ToString()!;
    environment[name] = variables[key]?.ToString() ?? string.Empty;
}

var report = new LaunchHelperReport(
    args.Skip(1).ToArray(),
    environment,
    Environment.CurrentDirectory);

File.WriteAllText(
    reportPath,
    JsonSerializer.Serialize(report),
    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

return 0;

internal sealed record LaunchHelperReport(
    string[] Args,
    IReadOnlyDictionary<string, string> Environment,
    string CurrentDirectory);
