using System.IO;

namespace QuickProxy.App.Lifecycle;

/// <summary>
/// Detects a genuinely absent configuration document for the first-run notice.
/// Only "not found" counts as missing: the probe never uses File.Exists (which
/// also reports false for access errors) and lets other IO failures propagate
/// instead of misreporting them as a first run.
/// </summary>
public static class ConfigPresenceProbe
{
    private const string ConfigFileName = "quickproxy.json";

    public static bool IsConfigMissing(string configDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configDirectory);

        try
        {
            _ = File.GetAttributes(Path.Combine(configDirectory, ConfigFileName));
            return false;
        }
        catch (FileNotFoundException)
        {
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
        // Access/permission/I-O failures deliberately propagate: a file that exists
        // but cannot be inspected must not be reported as a first run.
    }
}
