using QuickProxy.Core.Proxy;

namespace QuickProxy.Core.Tests.Proxy;

public sealed class ProxyServerComparerTests
{
    private const string Desired = "127.0.0.1:7890";

    [Theory]
    [InlineData("127.0.0.1:7890")]
    [InlineData("HTTP://127.0.0.1:7890")]
    [InlineData("http://127.0.0.1:7890")]
    public void SingleAddressWithSameMappingIsEquivalent(string observed)
    {
        Assert.True(ProxyServerComparer.AreEquivalent(Desired, observed));
    }

    [Fact]
    public void HttpAndHttpsEntriesWithSameAddressAreEquivalent()
    {
        Assert.True(ProxyServerComparer.AreEquivalent(
            Desired,
            "http=127.0.0.1:7890;https=127.0.0.1:7890"));
    }

    [Fact]
    public void ProtocolEntryOrderDoesNotChangeEquivalence()
    {
        Assert.True(ProxyServerComparer.AreEquivalent(
            Desired,
            "https=127.0.0.1:7890;http=127.0.0.1:7890"));
    }

    [Fact]
    public void HostCaseIsNormalizedWithoutLosingTheMapping()
    {
        Assert.True(ProxyServerComparer.AreEquivalent(
            "HTTP://HOST.Example:8080",
            "host.example:8080"));
        Assert.True(ProxyServerComparer.AreEquivalent(
            "host.example:8080",
            "http=HOST.EXAMPLE:8080;https=host.example:8080"));
    }

    [Fact]
    public void DifferentPortIsNotEquivalent()
    {
        Assert.False(ProxyServerComparer.AreEquivalent(Desired, "127.0.0.1:7891"));
        Assert.False(ProxyServerComparer.AreEquivalent(
            Desired,
            "http=127.0.0.1:7890;https=127.0.0.1:7891"));
    }

    [Fact]
    public void PortMappingMeaningIsPreserved()
    {
        Assert.False(ProxyServerComparer.AreEquivalent(
            "127.0.0.1:7890",
            "http=127.0.0.1:7890;https=127.0.0.1:7890;ftp=127.0.0.1:7890"));
        Assert.False(ProxyServerComparer.AreEquivalent(
            "127.0.0.1:7890",
            "http=127.0.0.1:7890;socks=127.0.0.1:7890"));
    }

    [Fact]
    public void SingleProtocolEntryIsNotProvablyEquivalent()
    {
        Assert.False(ProxyServerComparer.AreEquivalent(Desired, "http=127.0.0.1:7890"));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("127.0.0.1")]
    [InlineData("127.0.0.1:notaport")]
    [InlineData("http=127.0.0.1:7890;https")]
    [InlineData("http=127.0.0.1:7890;")]
    [InlineData("http = 127.0.0.1:7890;https=127.0.0.1:7890")]
    [InlineData("socks5=127.0.0.1:7890")]
    [InlineData("127.0.0.1:7890;127.0.0.1:7890")]
    public void UnknownOrUnprovableFormatIsDifferent(string observed)
    {
        Assert.False(ProxyServerComparer.AreEquivalent(Desired, observed));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a host:port")]
    public void InvalidSavedAddressIsNotEquivalentAndNeverThrows(string? saved)
    {
        Assert.False(ProxyServerComparer.AreEquivalent(saved, Desired));
        Assert.False(ProxyServerComparer.AreEquivalent(Desired, null));
    }

    [Fact]
    public void Ipv6BracketsArePreserved()
    {
        Assert.True(ProxyServerComparer.AreEquivalent("[::1]:8080", "[::1]:8080"));
        Assert.False(ProxyServerComparer.AreEquivalent("[::1]:8080", "::1:8080"));
    }
}
