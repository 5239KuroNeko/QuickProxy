using System.Reflection;

namespace QuickProxy.App.Services;

/// <summary>Display version from <see cref="Directory.Build.props"/> / assembly metadata.</summary>
public static class ProductVersion
{
    public static string Current { get; } = Read();

    private static string Read()
    {
        var info = typeof(ProductVersion).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion;

        if (!string.IsNullOrWhiteSpace(info))
        {
            var plus = info.IndexOf('+');
            return plus >= 0 ? info[..plus] : info;
        }

        var name = typeof(ProductVersion).Assembly.GetName().Version;
        return name is null ? "0.0.0" : $"{name.Major}.{name.Minor}.{name.Build}";
    }
}
