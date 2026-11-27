using System.IO;
using System.Runtime.InteropServices;

namespace QuickProxy.App.Configuration;

/// <summary>
/// Chooses the directory that holds quickproxy.json.
/// </summary>
/// <remarks>
/// A portable build keeps the configuration next to the executable. A packaged
/// (MSIX) build is installed under %ProgramFiles%\WindowsApps, which grants the
/// signed-in user read-only access, so it uses the package's LocalState folder
/// instead - the one location inside the package that stays writable.
/// </remarks>
public static class ConfigDirectoryResolver
{
    private const int ErrorSuccess = 0;
    private const int ErrorInsufficientBuffer = 122;
    private const int AppModelErrorNoPackage = 15700;

#pragma warning disable CA2211 // Mutable static is intentional: the test seam replaces the native package-identity probe.
    internal static Func<string?> CurrentPackageFamilyNameProbe = QueryPackageFamilyNameNative;
#pragma warning restore CA2211

    /// <summary>Resolves the configuration directory for the running build.</summary>
    public static string Resolve()
    {
        var packageFamilyName = TryGetPackageFamilyName();
        var directory = Resolve(
            packageFamilyName,
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            PortableHostDirectory());

        // Windows does not guarantee that LocalState already exists the first
        // time the application writes into it.
        if (!string.IsNullOrWhiteSpace(packageFamilyName))
        {
            Directory.CreateDirectory(directory);
        }

        return directory;
    }

    /// <summary>
    /// Directory that contains the running executable. Prefer
    /// <see cref="Environment.ProcessPath"/> so a single-file publish keeps
    /// <c>quickproxy.json</c> beside the .exe instead of any extraction folder
    /// that <see cref="AppContext.BaseDirectory"/> might report.
    /// </summary>
    internal static string PortableHostDirectory()
    {
        var processPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(processPath))
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(processPath));
            if (!string.IsNullOrWhiteSpace(directory))
            {
                return directory;
            }
        }

        return AppContext.BaseDirectory;
    }

    /// <summary>
    /// Pure decision: a build without package identity keeps the configuration
    /// beside the executable, a packaged build uses its LocalState folder.
    /// </summary>
    internal static string Resolve(string? packageFamilyName, string localApplicationData, string baseDirectory)
    {
        if (string.IsNullOrWhiteSpace(packageFamilyName))
        {
            return baseDirectory;
        }

        if (string.IsNullOrWhiteSpace(localApplicationData))
        {
            throw new InvalidOperationException(
                "A packaged QuickProxy build needs the LocalApplicationData folder to store its configuration.");
        }

        return Path.Combine(localApplicationData, "Packages", packageFamilyName, "LocalState");
    }

    private static string? TryGetPackageFamilyName()
    {
        // No try/catch on purpose: an unexpected probe failure must fail fast
        // (InvalidOperationException) instead of silently assuming portable.
        return CurrentPackageFamilyNameProbe();
    }

    private static string? QueryPackageFamilyNameNative()
    {
        var length = 0;
        var result = GetCurrentPackageFamilyName(ref length, IntPtr.Zero);
        if (result == AppModelErrorNoPackage)
        {
            return null;
        }

        if (result != ErrorInsufficientBuffer || length <= 0)
        {
            throw new InvalidOperationException($"GetCurrentPackageFamilyName failed with error {result}.");
        }

        var buffer = Marshal.AllocHGlobal(length * sizeof(char));
        try
        {
            result = GetCurrentPackageFamilyName(ref length, buffer);
            if (result != ErrorSuccess)
            {
                throw new InvalidOperationException($"GetCurrentPackageFamilyName failed with error {result}.");
            }

            var familyName = Marshal.PtrToStringUni(buffer);
            if (string.IsNullOrWhiteSpace(familyName))
            {
                throw new InvalidOperationException("GetCurrentPackageFamilyName succeeded but returned no package family name.");
            }

            return familyName;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetCurrentPackageFamilyName(
        ref int packageFamilyNameLength,
        IntPtr packageFamilyName);
}
