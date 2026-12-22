using System.Text.Json;

namespace ClaudeUsage.Cost;

/// <summary>API list price of one model in US dollars: per million tokens, and per web search request.</summary>
public sealed record ModelPrice(double Input, double Output, double CacheWrite5m, double CacheWrite1h, double CacheRead, double WebSearch = 0.01)
{
    public double Cost(TokenCounts tokens) =>
        (tokens.Input * Input
            + tokens.Output * Output
            + tokens.CacheWrite5m * CacheWrite5m
            + tokens.CacheWrite1h * CacheWrite1h
            + tokens.CacheRead * CacheRead) / 1_000_000
        + tokens.WebSearches * WebSearch;
}

/// <summary>
/// Anthropic's first-party API list prices. The built-in table was checked against the published
/// price list in December 2026; models it does not know are looked up in the price table Claude
/// Code caches in ~/.claude.json, so a newly released model is priced without an update.
/// </summary>
public sealed class PriceTable
{
    /// <summary>Suffix of a model key billed at the fast-mode rate.</summary>
    public const string FastSuffix = ":fast";
    /// <summary>Suffix of a model key billed at the long-prompt rate.</summary>
    public const string LongSuffix = ":long";

    private static readonly Dictionary<string, ModelPrice> BuiltIn = new(StringComparer.Ordinal)
    {
        ["claude-fable-5-2"] = new(8, 40, 10, 16, 0.2),
        ["claude-fable-5-2" + FastSuffix] = new(16, 80, 20, 32, 0.4),
        ["claude-fable-5-1"] = new(10, 50, 12.5, 20, 0.25),
        ["claude-fable-5"] = new(10, 50, 12.5, 20, 1),
        ["claude-opus-5-6"] = new(4, 20, 5, 8, 0.2),
        ["claude-opus-5-6" + FastSuffix] = new(8, 40, 10, 16, 0.4),
        ["claude-opus-5-5"] = new(4, 20, 5, 8, 0.2),
        ["claude-opus-5-5" + FastSuffix] = new(8, 40, 10, 16, 0.4),
        ["claude-opus-5"] = new(5, 25, 6.25, 10, 0.5),
        ["claude-opus-4-8"] = new(5, 25, 6.25, 10, 0.5),
        ["claude-opus-4-7"] = new(5, 25, 6.25, 10, 0.5),
        ["claude-opus-4-6"] = new(5, 25, 6.25, 10, 0.5),
        ["claude-opus-4-5"] = new(5, 25, 6.25, 10, 0.5),
        ["claude-sonnet-5-6"] = new(2, 10, 2.5, 4, 0.1),
        ["claude-sonnet-5-5"] = new(2, 10, 2.5, 4, 0.1),
        ["claude-sonnet-5"] = new(2, 10, 2.5, 4, 0.2),
        ["claude-sonnet-4-6"] = new(3, 15, 3.75, 6, 0.3),
        ["claude-haiku-5-5"] = new(0.1, 0.5, 0.125, 0.2, 0.01),
        ["claude-haiku-5-5" + LongSuffix] = new(0.5, 2.5, 0.625, 1, 0.05),
        ["claude-haiku-4-5"] = new(1, 5, 1.25, 2, 0.1),
    };

    private readonly Dictionary<string, ModelPrice> _fallback;

    public PriceTable(Dictionary<string, ModelPrice>? fallback = null)
    {
        _fallback = fallback ?? [];
    }

    /// <summary>Price of a model key as produced by <see cref="TranscriptParser"/>; false when the model is unknown.</summary>
    public bool TryGet(string modelKey, out ModelPrice price)
    {
        var (model, variant) = Split(modelKey);
        var name = BaseName(model);
        return BuiltIn.TryGetValue(name + variant, out price!)
            || BuiltIn.TryGetValue(name, out price!)
            || _fallback.TryGetValue(name, out price!);
    }

    /// <summary>Model id without the variant suffix, a dated snapshot suffix or a context-size tag.</summary>
    public static string BaseName(string modelKey)
    {
        var name = Split(modelKey).Model;
        var bracket = name.IndexOf('[');
        if (bracket >= 0)
        {
            name = name[..bracket];
        }
        var dash = name.LastIndexOf('-');
        if (dash > 0 && name.Length - dash - 1 == 8 && name.AsSpan(dash + 1).IndexOfAnyExceptInRange('0', '9') < 0)
        {
            name = name[..dash];
        }
        return name;
    }

    private static (string Model, string Variant) Split(string modelKey)
    {
        var colon = modelKey.LastIndexOf(':');
        return colon > 0 ? (modelKey[..colon], modelKey[colon..]) : (modelKey, "");
    }

    /// <summary>"claude-opus-5-5" → "Opus 5.5"; unknown shapes are returned unchanged.</summary>
    public static string DisplayName(string modelKey)
    {
        var name = BaseName(modelKey);
        if (!name.StartsWith("claude-", StringComparison.Ordinal))
        {
            return name;
        }
        var parts = name["claude-".Length..].Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return name;
        }
        var family = char.ToUpperInvariant(parts[0][0]) + parts[0][1..];
        return parts.Length == 1 ? family : $"{family} {string.Join('.', parts[1..])}";
    }

    /// <summary>
    /// Reads the price table Claude Code caches in its config file (key additionalModelCostsCache,
    /// dollars per million tokens). Returns an empty table when the file or the key is missing.
    /// </summary>
    public static Dictionary<string, ModelPrice> ReadClaudeCodeCache(string claudeJsonPath)
    {
        var prices = new Dictionary<string, ModelPrice>(StringComparer.Ordinal);
        try
        {
            if (!File.Exists(claudeJsonPath))
            {
                return prices;
            }
            using var stream = new FileStream(claudeJsonPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var doc = JsonDocument.Parse(stream);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("additionalModelCostsCache", out var cache)
                || cache.ValueKind != JsonValueKind.Object)
            {
                return prices;
            }

            foreach (var model in cache.EnumerateObject())
            {
                if (model.Value.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }
                var input = Num(model.Value, "inputTokens");
                var output = Num(model.Value, "outputTokens");
                if (input == null || output == null)
                {
                    continue;
                }
                prices[BaseName(model.Name)] = new ModelPrice(
                    input.Value,
                    output.Value,
                    Num(model.Value, "promptCacheWriteTokens") ?? input.Value * 1.25,
                    Num(model.Value, "promptCacheWrite1hTokens") ?? input.Value * 2,
                    Num(model.Value, "promptCacheReadTokens") ?? input.Value * 0.1,
                    Num(model.Value, "webSearchRequests") ?? 0.01);
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Without the cache, unknown models simply stay unpriced
        }
        return prices;
    }

    private static double? Num(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && number >= 0
            ? number
            : null;
}
