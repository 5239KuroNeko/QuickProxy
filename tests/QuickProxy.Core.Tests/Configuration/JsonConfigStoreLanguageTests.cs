using QuickProxy.Core.Configuration;
using QuickProxy.Core.Contracts;

namespace QuickProxy.Core.Tests.Configuration;

public sealed class JsonConfigStoreLanguageTests
{
    [Fact]
    public async Task LanguageRoundTripsThroughTheDocument()
    {
        using var directory = new TemporaryDirectory();
        var store = new JsonConfigStore(directory.Path);
        var config = new AppConfig(1, "http://127.0.0.1:7890", [], language: "ja");

        await store.SaveAsync(config, CancellationToken.None);
        var loaded = await new JsonConfigStore(directory.Path).LoadAsync(CancellationToken.None);

        Assert.Equal("ja", loaded.Language);
        Assert.Contains("\"language\": \"ja\"", await File.ReadAllTextAsync(
            Path.Combine(directory.Path, "quickproxy.json"),
            CancellationToken.None));
    }

    [Fact]
    public async Task MissingLanguageLoadsAsFollowSystem()
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(
            Path.Combine(directory.Path, "quickproxy.json"),
            """{"schemaVersion":1,"proxyAddress":"http://127.0.0.1:7890","applications":[]}""",
            CancellationToken.None);

        var loaded = await new JsonConfigStore(directory.Path).LoadAsync(CancellationToken.None);

        Assert.Null(loaded.Language);
    }

    [Fact]
    public async Task FollowSystemSavesWithoutLanguageField()
    {
        using var directory = new TemporaryDirectory();
        var store = new JsonConfigStore(directory.Path);

        await store.SaveAsync(new AppConfig(1, "http://127.0.0.1:7890", []), CancellationToken.None);
        var text = await File.ReadAllTextAsync(Path.Combine(directory.Path, "quickproxy.json"), CancellationToken.None);

        Assert.DoesNotContain("language", text, StringComparison.Ordinal);
        Assert.Null((await store.LoadAsync(CancellationToken.None)).Language);
    }

    [Fact]
    public async Task UnsupportedLanguageInDocumentIsIgnored()
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(
            Path.Combine(directory.Path, "quickproxy.json"),
            """{"schemaVersion":1,"proxyAddress":"http://127.0.0.1:7890","applications":[],"language":"fr"}""",
            CancellationToken.None);

        var loaded = await new JsonConfigStore(directory.Path).LoadAsync(CancellationToken.None);

        Assert.Null(loaded.Language);
    }
}
