using System.Globalization;
using System.Text.Json;

namespace ClaudeUsage.Cost;

/// <summary>Token counts of one or more API responses, split by how each kind is billed.</summary>
public readonly record struct TokenCounts(
    long Input,
    long Output,
    long CacheWrite5m,
    long CacheWrite1h,
    long CacheRead,
    long WebSearches)
{
    public bool IsEmpty => this == default;

    public static TokenCounts operator +(TokenCounts a, TokenCounts b) => new(
        a.Input + b.Input,
        a.Output + b.Output,
        a.CacheWrite5m + b.CacheWrite5m,
        a.CacheWrite1h + b.CacheWrite1h,
        a.CacheRead + b.CacheRead,
        a.WebSearches + b.WebSearches);
}

/// <summary>
/// The billable usage of one API response. <paramref name="Id"/> is unique per response and is what
/// duplicates are recognized by. <paramref name="Model"/> may carry a price variant suffix
/// (<see cref="PriceTable.FastSuffix"/>, <see cref="PriceTable.LongSuffix"/>).
/// </summary>
public sealed record UsageEntry(string Id, DateTime TimestampUtc, string Model, TokenCounts Tokens);

/// <summary>
/// Reads the token usage out of Claude Code transcript files (~/.claude/projects/**/*.jsonl).
/// Only the usage numbers, model names, ids and timestamps are looked at, never the conversation.
/// </summary>
public static class TranscriptParser
{
    // Haiku 5.5 bills prompts above this many tokens at a higher rate
    private const long LongPromptTokens = 100_000;

    private static ReadOnlySpan<byte> AssistantMarker => "\"type\":\"assistant\""u8;
    private static ReadOnlySpan<byte> UsageMarker => "\"usage\""u8;

    /// <summary>
    /// Adds the usage entries of one transcript line to <paramref name="into"/>: one for the response
    /// itself and one per advisor call inside it. Lines of any other kind add nothing.
    /// </summary>
    public static void ParseLine(ReadOnlyMemory<byte> line, List<UsageEntry> into)
    {
        // Cheap filter first: most lines are user turns, tool results and snapshots
        var span = line.Span;
        if (span.IndexOf(AssistantMarker) < 0 || span.IndexOf(UsageMarker) < 0)
        {
            return;
        }

        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Str(root, "type") != "assistant"
                || !root.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.Object
                || !message.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            var id = Str(message, "id") ?? Str(root, "uuid");
            var model = Str(message, "model");
            if (id == null || string.IsNullOrEmpty(model) || model.StartsWith('<')
                || !DateTime.TryParse(Str(root, "timestamp"), CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var timestamp))
            {
                return;
            }

            var tokens = Tokens(usage);
            if (!tokens.IsEmpty)
            {
                into.Add(new UsageEntry(id, timestamp, model + Variant(model, usage, tokens), tokens));
            }

            // The top-level usage covers the response only; advisor calls are billed on top, at their own model's rate
            if (usage.TryGetProperty("iterations", out var iterations) && iterations.ValueKind == JsonValueKind.Array)
            {
                var index = 0;
                foreach (var iteration in iterations.EnumerateArray())
                {
                    if (iteration.ValueKind == JsonValueKind.Object && Str(iteration, "type") == "advisor_message")
                    {
                        var advisorModel = Str(iteration, "model") ?? Str(root, "advisorModel");
                        var advisorTokens = Tokens(iteration);
                        if (!string.IsNullOrEmpty(advisorModel) && !advisorTokens.IsEmpty)
                        {
                            into.Add(new UsageEntry($"{id}#advisor{index}", timestamp, advisorModel, advisorTokens));
                        }
                    }
                    index++;
                }
            }
        }
        catch (JsonException)
        {
            // Not a complete JSON line; nothing to count
        }
    }

    private static TokenCounts Tokens(JsonElement usage)
    {
        var cacheWrite = Num(usage, "cache_creation_input_tokens");
        long write5m = cacheWrite, write1h = 0;
        if (usage.TryGetProperty("cache_creation", out var split) && split.ValueKind == JsonValueKind.Object)
        {
            var split5m = Num(split, "ephemeral_5m_input_tokens");
            var split1h = Num(split, "ephemeral_1h_input_tokens");
            var sum = split5m + split1h;
            if (sum == cacheWrite || cacheWrite == 0)
            {
                (write5m, write1h) = (split5m, split1h);
            }
            else if (sum > 0)
            {
                // The split does not add up to the total (seen next to advisor calls): keep the total, use the split's ratio
                write1h = (long)Math.Round((double)cacheWrite * split1h / sum);
                write5m = cacheWrite - write1h;
            }
        }

        long searches = 0;
        if (usage.TryGetProperty("server_tool_use", out var tools) && tools.ValueKind == JsonValueKind.Object)
        {
            searches = Num(tools, "web_search_requests");
        }

        return new TokenCounts(
            Num(usage, "input_tokens"),
            Num(usage, "output_tokens"),
            write5m,
            write1h,
            Num(usage, "cache_read_input_tokens"),
            searches);
    }

    private static string Variant(string model, JsonElement usage, TokenCounts tokens)
    {
        if (Str(usage, "speed") == "fast")
        {
            return PriceTable.FastSuffix;
        }
        var prompt = tokens.Input + tokens.CacheRead + tokens.CacheWrite5m + tokens.CacheWrite1h;
        return prompt > LongPromptTokens && model.StartsWith("claude-haiku-5-5", StringComparison.Ordinal)
            ? PriceTable.LongSuffix
            : "";
    }

    private static string? Str(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static long Num(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number)
            ? Math.Max(0, number)
            : 0;

    /// <summary>
    /// Reads the complete lines of a file from <paramref name="offset"/> on and returns the offset
    /// after the last complete line. A final line without a line break is left for the next call,
    /// because Claude Code may still be writing it.
    /// </summary>
    public static long ReadLines(string path, long offset, Action<ReadOnlyMemory<byte>> onLine)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
        stream.Seek(offset, SeekOrigin.Begin);

        var buffer = new byte[1 << 20];
        var filled = 0;
        while (true)
        {
            var read = stream.Read(buffer, filled, buffer.Length - filled);
            if (read == 0)
            {
                return offset;
            }
            filled += read;

            var start = 0;
            while (true)
            {
                var newline = buffer.AsSpan(start, filled - start).IndexOf((byte)'\n');
                if (newline < 0)
                {
                    break;
                }
                if (newline > 0)
                {
                    onLine(buffer.AsMemory(start, newline));
                }
                start += newline + 1;
            }
            offset += start;

            // Move the unfinished rest to the front; grow the buffer when a single line fills it
            filled -= start;
            if (filled > 0 && start > 0)
            {
                Buffer.BlockCopy(buffer, start, buffer, 0, filled);
            }
            if (filled == buffer.Length)
            {
                Array.Resize(ref buffer, buffer.Length * 2);
            }
        }
    }
}
