namespace QuickProxy.Core.Configuration;

/// <summary>
/// Validated proxy endpoint. <see cref="HttpUri"/> is the canonical absolute HTTP
/// URI without a trailing slash; <see cref="ServerAddress"/> is the canonical
/// host:port form used for the system ProxyServer value.
/// </summary>
public sealed record ProxyEndpoint
{
    private ProxyEndpoint(string httpUri, string serverAddress)
    {
        HttpUri = httpUri;
        ServerAddress = serverAddress;
    }

    public string HttpUri { get; }

    public string ServerAddress { get; }

    /// <summary>
    /// Accepts a bare host:port or an absolute HTTP URI with an explicit port.
    /// Rejects credentials, non-root paths, queries, fragments, whitespace,
    /// control characters, semicolons and other non-canonical input.
    /// </summary>
    /// <exception cref="FormatException">The value is not a safe HTTP proxy endpoint.</exception>
    public static ProxyEndpoint Parse(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new FormatException("Proxy address must not be empty.");
        }

        foreach (var character in value)
        {
            if (char.IsWhiteSpace(character) || char.IsControl(character))
            {
                throw new FormatException("Proxy address must not contain whitespace or control characters.");
            }
        }

        if (value.Contains(';') || value.Contains('\\') || value.Contains('%'))
        {
            throw new FormatException("Proxy address must not contain shell or escape characters.");
        }

        var candidate = value.Contains("://", StringComparison.Ordinal) ? value : "http://" + value;

        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException("Proxy address must be an absolute HTTP URI or a bare host:port.");
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new FormatException("Proxy address must not contain credentials.");
        }

        if (uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0)
        {
            throw new FormatException("Proxy address must not contain a path, query or fragment.");
        }

        // System.Uri canonicalizes Authority by dropping a default port (e.g. :80
        // for http), so the explicit-port rule must inspect the original syntax.
        if (!HasExplicitPort(candidate))
        {
            throw new FormatException("Proxy address must contain an explicit port.");
        }

        if (uri.Port is <= 0 or > 65535)
        {
            throw new FormatException("Proxy address port must be between 1 and 65535.");
        }

        var host = CanonicalHost(uri);
        var serverAddress = $"{host}:{uri.Port}";
        return new ProxyEndpoint($"http://{serverAddress}", serverAddress);
    }

    private static bool HasExplicitPort(string candidate)
    {
        var schemeSeparator = candidate.IndexOf("://", StringComparison.Ordinal);
        if (schemeSeparator < 0)
        {
            return false;
        }

        var authorityStart = schemeSeparator + 3;
        if (authorityStart >= candidate.Length)
        {
            return false;
        }

        var authorityEnd = candidate.IndexOfAny(['/', '?', '#'], authorityStart);
        var authority = authorityEnd < 0
            ? candidate[authorityStart..]
            : candidate[authorityStart..authorityEnd];

        if (authority.Length == 0)
        {
            return false;
        }

        if (authority[0] == '[')
        {
            var closingBracket = authority.IndexOf(']');
            return closingBracket >= 0 &&
                   authority.Length > closingBracket + 2 &&
                   authority[closingBracket + 1] == ':' &&
                   IsPortSyntax(authority[(closingBracket + 2)..]);
        }

        // Credentials are rejected separately; ignoring userinfo keeps this check
        // from mistaking a password colon for a port.
        var userInfoSeparator = authority.LastIndexOf('@');
        if (userInfoSeparator >= 0)
        {
            authority = authority[(userInfoSeparator + 1)..];
        }

        var portSeparator = authority.LastIndexOf(':');
        return portSeparator >= 0 && IsPortSyntax(authority[(portSeparator + 1)..]);
    }

    private static bool IsPortSyntax(string port)
    {
        if (port.Length == 0)
        {
            return false;
        }

        foreach (var character in port)
        {
            if (character is < '0' or > '9')
            {
                return false;
            }
        }

        return true;
    }

    private static string CanonicalHost(Uri uri)
    {
        var hostNameType = Uri.CheckHostName(uri.IdnHost);
        if (hostNameType == UriHostNameType.Unknown)
        {
            throw new FormatException("Proxy address host is not a valid domain name or IP address.");
        }

        return hostNameType == UriHostNameType.IPv6
            ? $"[{uri.IdnHost.ToLowerInvariant()}]"
            : uri.IdnHost.ToLowerInvariant();
    }
}
