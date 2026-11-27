using QuickProxy.Core.Configuration;

namespace QuickProxy.Core.Proxy;

/// <summary>
/// Proves whether an observed Windows <c>ProxyServer</c> value maps to the same
/// proxy endpoint as the saved tool address. Only formats whose mapping is
/// provably identical are equivalent; anything unrecognized is conservative and
/// reports a difference so an external configuration is never silently replaced.
/// </summary>
public static class ProxyServerComparer
{
    private const string HttpKey = "http";
    private const string HttpsKey = "https";

    /// <summary>
    /// Returns <see langword="true"/> only when both values are valid and describe
    /// exactly the same host and port mapping. Invalid input returns
    /// <see langword="false"/> instead of throwing.
    /// </summary>
    public static bool AreEquivalent(string? savedServer, string? observedServer)
    {
        if (!TryParseEndpoint(savedServer, out var saved) ||
            string.IsNullOrWhiteSpace(observedServer))
        {
            return false;
        }

        if (!observedServer.Contains('=', StringComparison.Ordinal))
        {
            return TryParseEndpoint(observedServer, out var single) &&
                   string.Equals(single, saved, StringComparison.Ordinal);
        }

        return TryParseProtocolList(observedServer, saved);
    }

    private static bool TryParseProtocolList(string observedServer, string savedServer)
    {
        var parts = observedServer.Split(';');
        if (parts.Length != 2)
        {
            return false;
        }

        var mappings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var part in parts)
        {
            var separator = part.IndexOf('=', StringComparison.Ordinal);
            if (separator <= 0 || separator != part.LastIndexOf('='))
            {
                return false;
            }

            var key = part[..separator];
            if (!string.Equals(key, HttpKey, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(key, HttpsKey, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!TryParseEndpoint(part[(separator + 1)..], out var canonical) ||
                !string.Equals(canonical, savedServer, StringComparison.Ordinal))
            {
                return false;
            }

            // A duplicate protocol entry is not a format we can prove.
            if (!mappings.TryAdd(key, canonical))
            {
                return false;
            }
        }

        return mappings.ContainsKey(HttpKey) && mappings.ContainsKey(HttpsKey);
    }

    private static bool TryParseEndpoint(string? value, out string serverAddress)
    {
        serverAddress = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        try
        {
            serverAddress = ProxyEndpoint.Parse(value).ServerAddress;
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
