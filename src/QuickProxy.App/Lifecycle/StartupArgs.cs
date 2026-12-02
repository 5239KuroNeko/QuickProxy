namespace QuickProxy.App.Lifecycle;

/// <summary>Command-line flags understood at process start.</summary>
public sealed record StartupArgs(bool Minimized, int DelaySeconds, Guid? LaunchAppId)
{
    private const string LaunchAppPrefix = "--launch-app=";

    public static StartupArgs Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        var minimized = false;
        var delay = 0;
        Guid? launchAppId = null;

        foreach (var arg in args)
        {
            if (string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase))
            {
                minimized = true;
            }
            else if (arg.StartsWith("--delay=", StringComparison.OrdinalIgnoreCase) &&
                     int.TryParse(arg["--delay=".Length..], out var parsed) &&
                     parsed is >= 0 and <= 300)
            {
                delay = parsed;
            }
            else if (arg.StartsWith(LaunchAppPrefix, StringComparison.OrdinalIgnoreCase) &&
                     Guid.TryParse(arg[LaunchAppPrefix.Length..], out var id))
            {
                launchAppId = id;
            }
        }

        return new StartupArgs(minimized, delay, launchAppId);
    }
}
