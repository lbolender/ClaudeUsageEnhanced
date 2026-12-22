using System.Text;
using ClaudeUsage.Cost;

namespace ClaudeUsage.Tests;

/// <summary>All transcript lines here are made up; no real transcript is used.</summary>
internal static class Lines
{
    public static string Assistant(string id, string timestamp, string model = "claude-opus-5-5",
        long input = 100, long output = 50, long write5m = 0, long write1h = 0, long read = 0, string extraUsage = "") =>
        "{\"type\":\"assistant\",\"timestamp\":\"" + timestamp + "\",\"sessionId\":\"s1\",\"message\":{\"id\":\"" + id
        + "\",\"model\":\"" + model + "\",\"role\":\"assistant\",\"content\":[],\"usage\":{\"input_tokens\":" + input
        + ",\"output_tokens\":" + output + ",\"cache_creation_input_tokens\":" + (write5m + write1h)
        + ",\"cache_read_input_tokens\":" + read + ",\"cache_creation\":{\"ephemeral_5m_input_tokens\":" + write5m
        + ",\"ephemeral_1h_input_tokens\":" + write1h + "}" + extraUsage + "}}}";

    public static List<UsageEntry> Parse(string line)
    {
        var entries = new List<UsageEntry>();
        TranscriptParser.ParseLine(Encoding.UTF8.GetBytes(line), entries);
        return entries;
    }
}

public class TranscriptParserTests
{
    [Fact]
    public void Reads_all_token_kinds_of_an_assistant_line()
    {
        var entry = Assert.Single(Lines.Parse(Lines.Assistant("msg_1", "2026-11-28T15:08:00.480Z",
            input: 10, output: 20, write5m: 30, write1h: 40, read: 50,
            extraUsage: ",\"server_tool_use\":{\"web_search_requests\":2,\"web_fetch_requests\":1}")));

        Assert.Equal("msg_1", entry.Id);
        Assert.Equal("claude-opus-5-5", entry.Model);
        Assert.Equal(new DateTime(2026, 11, 28, 15, 8, 0, 480, DateTimeKind.Utc), entry.TimestampUtc);
        Assert.Equal(new TokenCounts(10, 20, 30, 40, 50, 2), entry.Tokens);
    }

    [Theory]
    [InlineData("{\"type\":\"user\",\"timestamp\":\"2026-11-28T15:08:00Z\",\"message\":{\"role\":\"user\",\"content\":\"hi\"}}")]
    [InlineData("{\"type\":\"cost-state\",\"totalCostUSD\":1.5}")]
    [InlineData("not json at all \"type\":\"assistant\" \"usage\"")]
    public void Other_lines_add_nothing(string line)
    {
        Assert.Empty(Lines.Parse(line));
    }

    [Fact]
    public void A_quoted_assistant_line_inside_another_line_is_not_counted()
    {
        // A tool result that happens to contain transcript text
        var line = "{\"type\":\"user\",\"timestamp\":\"2026-11-28T15:08:00Z\",\"message\":{\"role\":\"user\",\"content\":\""
            + "\\\"type\\\":\\\"assistant\\\" \\\"usage\\\"\"},\"note\":\"\\\"type\\\":\\\"assistant\\\"\",\"x\":{\"usage\":1}}";
        Assert.Empty(Lines.Parse(line));
    }

    [Fact]
    public void Synthetic_messages_are_skipped()
    {
        Assert.Empty(Lines.Parse(Lines.Assistant("msg_1", "2026-11-28T15:08:00Z", model: "<synthetic>", input: 0, output: 0)));
    }

    [Fact]
    public void Advisor_calls_are_counted_on_top_at_their_own_model()
    {
        var iterations = ",\"iterations\":["
            + "{\"type\":\"message\",\"input_tokens\":100,\"output_tokens\":50},"
            + "{\"type\":\"advisor_message\",\"model\":\"claude-fable-5-2\",\"input_tokens\":7000,\"output_tokens\":900,\"cache_read_input_tokens\":0,\"cache_creation_input_tokens\":0}]";
        var entries = Lines.Parse(Lines.Assistant("msg_1", "2026-11-28T15:08:00Z", extraUsage: iterations));

        Assert.Equal(2, entries.Count);
        Assert.Equal(new TokenCounts(100, 50, 0, 0, 0, 0), entries[0].Tokens);
        Assert.Equal("claude-fable-5-2", entries[1].Model);
        Assert.Equal(new TokenCounts(7000, 900, 0, 0, 0, 0), entries[1].Tokens);
        Assert.NotEqual(entries[0].Id, entries[1].Id);
    }

    [Fact]
    public void A_cache_split_that_does_not_add_up_keeps_the_total()
    {
        var line = "{\"type\":\"assistant\",\"timestamp\":\"2026-11-28T15:08:00Z\",\"message\":{\"id\":\"msg_1\",\"model\":\"claude-opus-5-5\","
            + "\"usage\":{\"input_tokens\":1,\"output_tokens\":1,\"cache_creation_input_tokens\":1000,"
            + "\"cache_creation\":{\"ephemeral_5m_input_tokens\":500,\"ephemeral_1h_input_tokens\":1500}}}}";
        var tokens = Assert.Single(Lines.Parse(line)).Tokens;
        Assert.Equal(1000, tokens.CacheWrite5m + tokens.CacheWrite1h);
        Assert.Equal(750, tokens.CacheWrite1h);
    }

    [Fact]
    public void Fast_mode_and_long_haiku_prompts_get_a_price_variant()
    {
        var fast = Assert.Single(Lines.Parse(Lines.Assistant("msg_1", "2026-11-28T15:08:00Z", extraUsage: ",\"speed\":\"fast\"")));
        Assert.Equal("claude-opus-5-5" + PriceTable.FastSuffix, fast.Model);

        var longPrompt = Assert.Single(Lines.Parse(Lines.Assistant("msg_2", "2026-11-28T15:08:00Z", model: "claude-haiku-5-5", input: 500, read: 120_000)));
        Assert.Equal("claude-haiku-5-5" + PriceTable.LongSuffix, longPrompt.Model);

        var shortPrompt = Assert.Single(Lines.Parse(Lines.Assistant("msg_3", "2026-11-28T15:08:00Z", model: "claude-haiku-5-5", input: 500)));
        Assert.Equal("claude-haiku-5-5", shortPrompt.Model);
    }
}

public class PriceTableTests
{
    [Fact]
    public void Prices_every_token_kind()
    {
        var prices = new PriceTable();
        Assert.True(prices.TryGet("claude-opus-5-5", out var price));
        // 1M of each kind: 4 + 20 + 5 + 8 + 0.2, plus 3 searches at 1 cent
        var cost = price.Cost(new TokenCounts(1_000_000, 1_000_000, 1_000_000, 1_000_000, 1_000_000, 3));
        Assert.Equal(37.23, cost, 6);
    }

    [Theory]
    [InlineData("claude-haiku-4-5-20251001", "claude-haiku-4-5")]
    [InlineData("claude-opus-5[1m]", "claude-opus-5")]
    [InlineData("claude-opus-5-5:fast", "claude-opus-5-5")]
    [InlineData("claude-opus-5-5", "claude-opus-5-5")]
    public void Base_name_drops_snapshot_dates_tags_and_variants(string key, string expected)
    {
        Assert.Equal(expected, PriceTable.BaseName(key));
    }

    [Theory]
    [InlineData("claude-opus-5-6", 37.2)]
    [InlineData("claude-opus-5-6:fast", 74.4)]
    [InlineData("claude-sonnet-5-6", 18.6)]
    public void The_5_6_models_are_built_in(string model, double perMillionOfEachKind)
    {
        Assert.True(new PriceTable().TryGet(model, out var price));
        Assert.Equal(perMillionOfEachKind, price.Cost(new TokenCounts(1_000_000, 1_000_000, 1_000_000, 1_000_000, 1_000_000, 0)), 6);
    }

    [Fact]
    public void Variants_use_their_own_price_or_fall_back_to_the_base_price()
    {
        var prices = new PriceTable();
        Assert.True(prices.TryGet("claude-opus-5-5:fast", out var fast));
        Assert.Equal(8, fast.Input);
        Assert.True(prices.TryGet("claude-haiku-5-5:long", out var longPrompt));
        Assert.Equal(0.5, longPrompt.Input);
        Assert.True(prices.TryGet("claude-sonnet-5-5:fast", out var noFastPrice));
        Assert.Equal(2, noFastPrice.Input);
    }

    [Fact]
    public void Unknown_models_come_from_the_fallback_or_stay_unpriced()
    {
        Assert.False(new PriceTable().TryGet("claude-nova-9", out _));
        var prices = new PriceTable(new() { ["claude-nova-9"] = new ModelPrice(1, 2, 3, 4, 5) });
        Assert.True(prices.TryGet("claude-nova-9", out var price));
        Assert.Equal(2, price.Output);
    }

    [Fact]
    public void Reads_the_price_cache_of_claude_code()
    {
        var dir = Directory.CreateTempSubdirectory("claudeusage-tests-").FullName;
        try
        {
            var path = Path.Combine(dir, ".claude.json");
            File.WriteAllText(path, "{\"projects\":{\"c:/a\":{},\"C:/a\":{}},\"additionalModelCostsCache\":{\"claude-nova-9\":"
                + "{\"inputTokens\":3,\"outputTokens\":15,\"promptCacheWriteTokens\":3.75,\"promptCacheWrite1hTokens\":6,\"promptCacheReadTokens\":0.3,\"webSearchRequests\":0.01}}}");
            var price = PriceTable.ReadClaudeCodeCache(path)["claude-nova-9"];
            Assert.Equal(new ModelPrice(3, 15, 3.75, 6, 0.3, 0.01), price);
            Assert.Empty(PriceTable.ReadClaudeCodeCache(Path.Combine(dir, "missing.json")));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData("claude-opus-5-6", "Opus 5.6")]
    [InlineData("claude-opus-5-5", "Opus 5.5")]
    [InlineData("claude-fable-5-2", "Fable 5.2")]
    [InlineData("claude-opus-5", "Opus 5")]
    [InlineData("claude-haiku-4-5-20251001", "Haiku 4.5")]
    [InlineData("some-other-model", "some-other-model")]
    public void Display_names(string key, string expected)
    {
        Assert.Equal(expected, PriceTable.DisplayName(key));
    }
}

public class PriceSourceTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 11, 28, 12, 0, 0);

    private readonly string _dir = Directory.CreateTempSubdirectory("claudeusage-tests-").FullName;

    private string ConfigPath => Path.Combine(_dir, ".claude.json");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private void WriteInputPrice(int dollars) => File.WriteAllText(ConfigPath,
        "{\"additionalModelCostsCache\":{\"claude-nova-9\":{\"inputTokens\":" + dollars + ",\"outputTokens\":0}}}");

    private static CostLedger LedgerWithNewModel()
    {
        var ledger = new CostLedger();
        ledger.Add(new UsageEntry("msg_1", Now, "claude-nova-9", new TokenCounts(1_000_000, 0, 0, 0, 0, 0)), TimeZoneInfo.Utc, Now);
        return ledger;
    }

    [Fact]
    public void A_model_that_appears_while_running_is_priced_at_the_next_scan()
    {
        var ledger = LedgerWithNewModel();
        var source = new PriceSource(ConfigPath);
        File.WriteAllText(ConfigPath, "{}");
        Assert.True(source.Summarize(ledger, Now, Now).HasUnpriced);

        WriteInputPrice(3);
        var summary = source.Summarize(ledger, Now, Now.AddMinutes(3));
        Assert.False(summary.HasUnpriced);
        Assert.Equal(3, summary.Today, 6);
    }

    [Fact]
    public void Known_prices_are_read_again_only_after_some_hours()
    {
        var ledger = LedgerWithNewModel();
        var source = new PriceSource(ConfigPath);
        WriteInputPrice(3);
        Assert.Equal(3, source.Summarize(ledger, Now, Now).Today, 6);

        WriteInputPrice(4);
        Assert.Equal(3, source.Summarize(ledger, Now, Now.AddMinutes(3)).Today, 6);
        Assert.Equal(4, source.Summarize(ledger, Now, Now.AddHours(7)).Today, 6);
    }
}

public class CostLedgerTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("claudeusage-tests-").FullName;
    // Fixed zone two hours ahead of UTC, so day boundaries differ from UTC
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(2), "test", "test");
    private static readonly DateTime Now = new(2026, 11, 28, 16, 0, 0);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static UsageEntry Entry(string id, string utc, string model = "claude-opus-5-5", long output = 1_000_000) =>
        new(id, DateTime.Parse(utc, null, System.Globalization.DateTimeStyles.AdjustToUniversal), model, new TokenCounts(0, output, 0, 0, 0, 0));

    [Fact]
    public void Counts_each_response_once()
    {
        var ledger = new CostLedger();
        Assert.True(ledger.Add(Entry("msg_1", "2026-11-28T10:00:00Z"), Zone, Now));
        Assert.False(ledger.Add(Entry("msg_1", "2026-11-28T10:00:00Z"), Zone, Now));
        Assert.True(ledger.Add(Entry("msg_2", "2026-11-28T10:00:00Z"), Zone, Now));

        var summary = ledger.Summarize(Now, new PriceTable());
        Assert.Equal(40, summary.Today, 6);
        Assert.Equal(40, summary.Month, 6);
    }

    [Fact]
    public void Days_follow_local_time()
    {
        var ledger = new CostLedger();
        // 22:30 UTC on the 27th is 00:30 on the 28th in the test zone
        ledger.Add(Entry("msg_1", "2026-11-27T22:30:00Z"), Zone, Now);
        ledger.Add(Entry("msg_2", "2026-11-27T21:30:00Z"), Zone, Now);
        // 23:00 UTC on Oct 31 is already November locally
        ledger.Add(Entry("msg_3", "2026-10-31T23:00:00Z"), Zone, Now);
        ledger.Add(Entry("msg_4", "2026-10-31T21:00:00Z"), Zone, Now);

        var summary = ledger.Summarize(Now, new PriceTable());
        Assert.Equal(20, summary.Today, 6);
        Assert.Equal(60, summary.Month, 6);
        Assert.Equal(20, summary.Days[26], 6);
        Assert.Equal(20, summary.Days[0], 6);
        Assert.Equal(30, summary.Days.Count);
    }

    [Fact]
    public void Entries_before_the_previous_month_are_ignored()
    {
        var ledger = new CostLedger();
        Assert.False(ledger.Add(Entry("msg_1", "2026-09-15T10:00:00Z"), Zone, Now));
        Assert.True(ledger.Add(Entry("msg_2", "2026-10-15T10:00:00Z"), Zone, Now));
        Assert.DoesNotContain(ledger.Days.Keys, d => d.StartsWith("2026-09"));
    }

    [Fact]
    public void Models_are_listed_by_cost_and_unknown_ones_flag_the_total()
    {
        var ledger = new CostLedger();
        ledger.Add(Entry("msg_1", "2026-11-28T10:00:00Z", "claude-opus-5-5"), Zone, Now);
        ledger.Add(Entry("msg_2", "2026-11-20T10:00:00Z", "claude-fable-5-2"), Zone, Now);
        ledger.Add(Entry("msg_3", "2026-11-20T10:00:00Z", "claude-opus-5-5:fast"), Zone, Now);
        ledger.Add(Entry("msg_4", "2026-11-20T10:00:00Z", "claude-nova-9"), Zone, Now);

        var summary = ledger.Summarize(Now, new PriceTable());
        Assert.True(summary.HasUnpriced);
        Assert.Equal(100, summary.Month, 6);
        Assert.Equal(["claude-opus-5-5", "claude-fable-5-2", "claude-nova-9"], summary.Models.Select(m => m.Model));
        Assert.Equal(60, summary.Models[0].Month, 6);
        Assert.Equal(20, summary.Models[0].Today, 6);
        Assert.False(summary.Models[2].Priced);
    }

    [Fact]
    public void Only_days_with_an_unknown_model_are_flagged()
    {
        var ledger = new CostLedger();
        ledger.Add(Entry("msg_1", "2026-11-28T10:00:00Z", "claude-opus-5-5"), Zone, Now);
        ledger.Add(Entry("msg_2", "2026-11-20T10:00:00Z", "claude-opus-5-5"), Zone, Now);
        ledger.Add(Entry("msg_3", "2026-11-20T10:00:00Z", "claude-nova-9"), Zone, Now);

        var summary = ledger.Summarize(Now, new PriceTable());
        Assert.Equal(summary.Days.Count, summary.UnpricedDays.Count);
        Assert.True(summary.UnpricedDays[19]);
        Assert.False(summary.UnpricedDays[27]);
        Assert.False(summary.UnpricedDays[0]);
        Assert.Equal(20, summary.Days[19], 6);
    }

    [Fact]
    public void Survives_saving_and_loading()
    {
        var path = Path.Combine(_dir, "cost-ledger.json");
        var ledger = new CostLedger();
        ledger.Add(new UsageEntry("msg_1", new DateTime(2026, 11, 28, 10, 0, 0, DateTimeKind.Utc), "claude-opus-5-5", new TokenCounts(1, 2, 3, 4, 5, 6)), Zone, Now);
        ledger.Files[@"C:\x\a.jsonl"] = 1234;
        ledger.Save(path);

        var loaded = CostLedger.Load(path);
        Assert.Equal(new TokenCounts(1, 2, 3, 4, 5, 6), loaded.Days["2026-11-28"]["claude-opus-5-5"]);
        Assert.Equal(1234, loaded.Files[@"c:\X\a.jsonl"]);
        Assert.False(loaded.Add(Entry("msg_1", "2026-11-28T10:00:00Z"), Zone, Now));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void A_broken_file_loads_as_an_empty_ledger()
    {
        var path = Path.Combine(_dir, "cost-ledger.json");
        File.WriteAllText(path, "{\"version\":1,\"days\":{");
        Assert.Empty(CostLedger.Load(path).Days);
    }

    [Fact]
    public void Old_ids_are_forgotten_but_their_totals_stay()
    {
        var ledger = new CostLedger();
        ledger.Add(Entry("msg_1", "2026-10-15T10:00:00Z"), Zone, Now);
        ledger.Prune(Now);
        Assert.Contains("2026-10", ledger.Seen.Keys);
        ledger.Prune(Now.AddMonths(1));
        Assert.DoesNotContain("2026-10", ledger.Seen.Keys);
        Assert.Contains("2026-10-15", ledger.Days.Keys);
    }
}

public class TranscriptScannerTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("claudeusage-tests-").FullName;
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.Utc;
    private static readonly DateTime Now = new(2026, 11, 28, 16, 0, 0);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Write(string relativePath, string content)
    {
        var path = Path.Combine(_dir, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private static double Month(CostLedger ledger) => ledger.Summarize(Now, new PriceTable()).Month;

    // One response with 1M output tokens on Opus 5.5 costs 20 dollars
    private static string Line(string id) => Lines.Assistant(id, "2026-11-28T10:00:00Z", input: 0, output: 1_000_000) + "\n";

    [Fact]
    public void Counts_streamed_copies_and_copies_in_other_files_once()
    {
        Write(@"project\s1.jsonl", Line("msg_1") + Line("msg_1") + Line("msg_2"));
        Write(@"project\s2.jsonl", Line("msg_1") + Line("msg_3"));
        Write(@"project\s1\subagents\agent-a.jsonl", Line("msg_4"));
        Write(@"project\s1\subagents\workflows\wf_1\agent-b.jsonl", Line("msg_5"));
        Write(@"project\s1\tool-results\out.txt", Line("msg_6"));

        var ledger = new CostLedger();
        Assert.True(TranscriptScanner.Scan(_dir, ledger, Zone, Now));
        Assert.Equal(100, Month(ledger), 6);
    }

    [Fact]
    public void A_second_scan_changes_nothing()
    {
        Write("s1.jsonl", Line("msg_1"));
        var ledger = new CostLedger();
        TranscriptScanner.Scan(_dir, ledger, Zone, Now);
        Assert.False(TranscriptScanner.Scan(_dir, ledger, Zone, Now));
        Assert.Equal(20, Month(ledger), 6);
    }

    [Fact]
    public void Continues_after_the_last_complete_line()
    {
        var full = Line("msg_2");
        var path = Write("s1.jsonl", Line("msg_1") + full[..(full.Length / 2)]);
        var ledger = new CostLedger();
        TranscriptScanner.Scan(_dir, ledger, Zone, Now);
        Assert.Equal(20, Month(ledger), 6);
        Assert.Equal(Encoding.UTF8.GetByteCount(Line("msg_1")), ledger.Files[path]);

        // Claude Code finishes the line and adds another one
        File.AppendAllText(path, full[(full.Length / 2)..] + Line("msg_3"));
        Assert.True(TranscriptScanner.Scan(_dir, ledger, Zone, Now));
        Assert.Equal(60, Month(ledger), 6);
        Assert.Equal(new FileInfo(path).Length, ledger.Files[path]);
    }

    [Fact]
    public void A_shortened_file_is_read_again_without_double_counting()
    {
        var path = Write("s1.jsonl", Line("msg_1") + Line("msg_2") + Line("msg_3"));
        var ledger = new CostLedger();
        TranscriptScanner.Scan(_dir, ledger, Zone, Now);

        File.WriteAllText(path, Line("msg_1") + Line("msg_4"));
        TranscriptScanner.Scan(_dir, ledger, Zone, Now);
        Assert.Equal(80, Month(ledger), 6);
    }

    [Fact]
    public void Totals_stay_when_a_transcript_is_deleted()
    {
        var path = Write("s1.jsonl", Line("msg_1"));
        var ledger = new CostLedger();
        TranscriptScanner.Scan(_dir, ledger, Zone, Now);

        File.Delete(path);
        Assert.True(TranscriptScanner.Scan(_dir, ledger, Zone, Now));
        Assert.Empty(ledger.Files);
        Assert.Equal(20, Month(ledger), 6);
    }

    [Fact]
    public void Lines_longer_than_the_read_buffer_are_handled()
    {
        // A 3 MB line of another kind between two assistant lines
        var big = "{\"type\":\"api-request-blob\",\"data\":\"" + new string('x', 3 << 20) + "\"}\n";
        Write("s1.jsonl", Line("msg_1") + big + Line("msg_2"));
        var ledger = new CostLedger();
        TranscriptScanner.Scan(_dir, ledger, Zone, Now);
        Assert.Equal(40, Month(ledger), 6);
    }

    [Fact]
    public void A_missing_folder_is_not_an_error()
    {
        Assert.False(TranscriptScanner.Scan(Path.Combine(_dir, "nope"), new CostLedger(), Zone, Now));
    }
}
