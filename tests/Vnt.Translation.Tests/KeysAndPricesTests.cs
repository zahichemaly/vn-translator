using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Projects;
using Vnt.Testing;

namespace Vnt.Translation.Tests;

[TestClass]
public sealed class KeysAndPricesTests
{
    private const string Key = "sk-test-0123456789abcdef";

    [TestMethod]
    public void SavedKeys_AreEncrypted_AndFoundAgain()
    {
        using var temp = new TempDirectory();
        var store = new ApiKeyStore(temp.Root, _ => null);

        store.Save("anthropic", $"  {Key}\n");

        string file = File.ReadAllText(Path.Combine(temp.Root, ApiKeyStore.FileName));
        Assert.IsFalse(file.Contains("0123456789", StringComparison.Ordinal), "The key isn't readable in the file.");
        StringAssert.Contains(file, "\"anthropic\"");

        ApiKey? found = new ApiKeyStore(temp.Root, _ => null).Find("anthropic", "ANTHROPIC_API_KEY");
        Assert.IsNotNull(found);
        Assert.AreEqual(Key, found.Value, "Trimmed when saved.");
        Assert.AreEqual(ApiKeySource.Saved, found.Source);
        Assert.AreEqual("…cdef", found.Masked);
        Assert.IsNull(store.Find("openai", "OPENAI_API_KEY"));
    }

    [TestMethod]
    public void EnvironmentVariables_WinOverSavedKeys()
    {
        using var temp = new TempDirectory();
        var store = new ApiKeyStore(temp.Root, name => name == "ANTHROPIC_API_KEY" ? "sk-from-env-9999" : null);
        store.Save("anthropic", Key);

        ApiKey? found = store.Find("anthropic", "ANTHROPIC_API_KEY");

        Assert.AreEqual("sk-from-env-9999", found?.Value);
        Assert.AreEqual(ApiKeySource.Environment, found?.Source);
        Assert.AreEqual("ANTHROPIC_API_KEY", found?.Variable);
    }

    [TestMethod]
    public void RemovedKeys_AreGone()
    {
        using var temp = new TempDirectory();
        var store = new ApiKeyStore(temp.Root, _ => null);
        store.Save("anthropic", Key);
        store.Save("openai", "sk-openai-key-5555");

        Assert.IsTrue(store.Remove("anthropic"));
        Assert.IsFalse(store.Remove("anthropic"));
        CollectionAssert.AreEqual(new[] { "openai" }, store.Saved().Keys.ToArray());
    }

    [TestMethod]
    public void AnUnreadableKeyFile_SaysToSaveTheKeyAgain()
    {
        using var temp = new TempDirectory();
        temp.WriteFile(ApiKeyStore.FileName, "{ \"anthropic\": \"AAAAnotdpapi\" }");

        VntException error = Assert.ThrowsExactly<VntException>(() => new ApiKeyStore(temp.Root, _ => null).Find("anthropic", null));
        StringAssert.Contains(error.Message, "vnt config api-key");
    }

    [TestMethod]
    public void PriceTable_KnowsCurrentClaudeModels_AndCountsCacheReadsCheaper()
    {
        ModelPrices? opus = PriceTable.Find("claude-opus-5-5");

        Assert.IsNotNull(opus);
        Assert.AreEqual(4m, opus.Input);
        Assert.AreEqual(20m, opus.Output);
        StringAssert.StartsWith(opus.Source, "vnt price table, ");
        Assert.IsNull(PriceTable.Find("some-local-model"));

        // 1M input tokens, half of them read from the cache, and 100K output tokens.
        decimal? cost = PriceTable.Cost(opus, new TokenUsage(1_000_000, 100_000, CacheReadTokens: 500_000));
        Assert.AreEqual(2m + 0.1m + 2m, cost);
        Assert.IsNull(PriceTable.Cost(null, new TokenUsage(1000, 1000)));
        Assert.AreEqual("$4 / $20 per million tokens (input / output)", PriceTable.Describe(opus));
    }
}
