using QuickProxy.Core.Configuration;
using QuickProxy.Core.Contracts;

namespace QuickProxy.Core.Tests.Configuration;

public sealed class AppConfigTests
{
    [Fact]
    public void DefaultAddressAndEmptyApps()
    {
        var config = AppConfig.Default;

        Assert.Equal(1, config.SchemaVersion);
        Assert.Equal("http://127.0.0.1:7890", config.ProxyAddress);
        Assert.Equal(AppConfig.DefaultNoProxy, config.NoProxy);
        Assert.Empty(config.Applications);
    }

    [Fact]
    public void CustomNoProxyIsPreserved()
    {
        var config = new AppConfig(1, "http://127.0.0.1:7890", [], "localhost,10.0.0.0/8");

        Assert.Equal("localhost,10.0.0.0/8", config.NoProxy);
    }

    [Fact]
    public void EmptyNoProxyFallsBackToDefault()
    {
        var config = new AppConfig(1, "http://127.0.0.1:7890", [], "");

        Assert.Equal(AppConfig.DefaultNoProxy, config.NoProxy);
    }

    [Fact]
    public void WhitespaceNoProxyFallsBackToDefault()
    {
        var config = new AppConfig(1, "http://127.0.0.1:7890", [], "   ");

        Assert.Equal(AppConfig.DefaultNoProxy, config.NoProxy);
    }

    [Theory]
    [InlineData("ftp://proxy.example.com:8080")]
    [InlineData("socks5://proxy.example.com:1080")]
    [InlineData("https://proxy.example.com:8443")]
    [InlineData("http://user:secret@proxy.example.com:8080")]
    [InlineData("http://proxy.example.com:8080/path")]
    [InlineData("http://proxy.example.com:8080?x=1")]
    [InlineData("http://proxy.example.com:8080#fragment")]
    [InlineData("proxy.example.com:8080\n")]
    [InlineData("proxy.example.com:8080; calc")]
    [InlineData("proxy.example.com:")]
    [InlineData("proxy.example.com:0")]
    [InlineData("proxy.example.com:65536")]
    [InlineData("proxy.example.com:notaport")]
    [InlineData("http://proxy.example.com")]
    [InlineData("")]
    [InlineData("  proxy.example.com:8080")]
    public void RejectUnsafeEndpoints(string value)
    {
        Assert.Throws<FormatException>(() => ProxyEndpoint.Parse(value));
    }

    [Theory]
    [InlineData("127.0.0.1:7890", "http://127.0.0.1:7890", "127.0.0.1:7890")]
    [InlineData("http://127.0.0.1:7890", "http://127.0.0.1:7890", "127.0.0.1:7890")]
    [InlineData("HTTP://Proxy.Example.COM:8080/", "http://proxy.example.com:8080", "proxy.example.com:8080")]
    [InlineData("[::1]:8080", "http://[::1]:8080", "[::1]:8080")]
    [InlineData("proxy.example.com:80", "http://proxy.example.com:80", "proxy.example.com:80")]
    [InlineData("http://proxy.example.com:80", "http://proxy.example.com:80", "proxy.example.com:80")]
    [InlineData("HTTP://Proxy.Example.COM:80/", "http://proxy.example.com:80", "proxy.example.com:80")]
    [InlineData("[::1]:80", "http://[::1]:80", "[::1]:80")]
    public void ParseCanonicalizesEndpoint(string value, string expectedHttpUri, string expectedServerAddress)
    {
        var endpoint = ProxyEndpoint.Parse(value);

        Assert.Equal(expectedHttpUri, endpoint.HttpUri);
        Assert.Equal(expectedServerAddress, endpoint.ServerAddress);
    }

    [Fact]
    public void ArgumentsNullBecomesEmptyAndBlankWorkingDirectoryBecomesNull()
    {
        var entry = new AppEntry(Guid.NewGuid(), "Tool", @"C:\Tools\tool.exe", null!, "   ");

        Assert.Equal(string.Empty, entry.Arguments);
        Assert.Null(entry.WorkingDirectory);
        Assert.False(entry.InjectProxyServer);
    }

    [Fact]
    public void InjectProxyServerDefaultsToFalseAndCanBeEnabled()
    {
        var off = new AppEntry(Guid.NewGuid(), "Off", @"C:\Tools\off.exe", string.Empty, null);
        var on = new AppEntry(Guid.NewGuid(), "On", @"C:\Tools\on.exe", string.Empty, null, injectProxyServer: true);

        Assert.False(off.InjectProxyServer);
        Assert.True(on.InjectProxyServer);
    }
}
