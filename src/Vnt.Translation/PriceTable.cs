using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Vnt.Core.Projects;

namespace Vnt.Translation;

/// <summary>
/// The small, dated price table built into vnt (<c>Prices.json</c>). The providers' APIs don't report prices, so
/// vnt copies a known model's price into the project when it's chosen; unknown models show "price unknown".
/// </summary>
public static class PriceTable
{
    private static readonly Lazy<(string Date, Dictionary<string, ModelPrices> Models)> Table = new(Load);

    /// <summary>When the prices were last checked.</summary>
    public static string Date => Table.Value.Date;

    /// <summary>The model's prices, or null when the table doesn't know it.</summary>
    public static ModelPrices? Find(string modelId) =>
        Table.Value.Models.GetValueOrDefault(modelId);

    /// <summary>Estimated cost in dollars of the tokens used, or null without prices.</summary>
    public static decimal? Cost(ModelPrices? prices, TokenUsage usage)
    {
        if (prices is null)
        {
            return null;
        }

        long cacheRead = Math.Min(usage.CacheReadTokens, usage.InputTokens);
        decimal input = (usage.InputTokens - cacheRead) * prices.Input + cacheRead * (prices.CacheRead ?? prices.Input);
        return (input + usage.OutputTokens * prices.Output) / 1_000_000m;
    }

    /// <summary>"$4 / $20 per million tokens (input / output)".</summary>
    public static string Describe(ModelPrices? prices) => prices is null
        ? "price unknown"
        : $"${Format(prices.Input)} / ${Format(prices.Output)} per million tokens (input / output)";

    private static string Format(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static (string Date, Dictionary<string, ModelPrices> Models) Load()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Vnt.Translation.Prices.json")
            ?? throw new InvalidOperationException("The built-in price table is missing.");
        using JsonDocument document = JsonDocument.Parse(stream);
        string date = document.RootElement.GetProperty("date").GetString() ?? "";
        string source = $"vnt price table, {date}";
        var models = new Dictionary<string, ModelPrices>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonProperty model in document.RootElement.GetProperty("models").EnumerateObject())
        {
            JsonElement value = model.Value;
            models[model.Name] = new ModelPrices(
                value.GetProperty("input").GetDecimal(),
                value.GetProperty("output").GetDecimal(),
                value.TryGetProperty("cacheRead", out JsonElement cacheRead) ? cacheRead.GetDecimal() : null,
                source);
        }

        return (date, models);
    }
}
