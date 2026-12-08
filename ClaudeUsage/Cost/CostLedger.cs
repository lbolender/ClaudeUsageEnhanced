using System.Globalization;
using System.Text.Json;

namespace ClaudeUsage.Cost;

/// <summary>Cost of one model: this month and today, in US dollars at API list prices.</summary>
public sealed record ModelCost(string Model, double Month, double Today, bool Priced);

/// <summary>
/// What the UI shows. <paramref name="Days"/> holds the cost of each day of the month (index 0 is
/// the 1st). <paramref name="HasUnpriced"/> means some usage belongs to a model without a known
/// price, so the totals are a lower bound; <paramref name="UnpricedDays"/> says the same of each day.
/// </summary>
public sealed record CostSummary(
    DateOnly Day,
    double Today,
    double Month,
    bool HasUnpriced,
    IReadOnlyList<ModelCost> Models,
    IReadOnlyList<double> Days,
    IReadOnlyList<bool> UnpricedDays);

/// <summary>
/// Durable token totals per local day and model, plus what is needed to continue a scan: how far
/// each transcript file was read and which responses were already counted. Tokens are stored rather
/// than dollars so a corrected price applies to the past as well. Because the totals live here,
/// they stay correct after Claude Code deletes old transcripts.
/// </summary>
public sealed class CostLedger
{
    private const int FormatVersion = 1;

    /// <summary>"yyyy-MM-dd" (local) → model key → tokens.</summary>
    public Dictionary<string, Dictionary<string, TokenCounts>> Days { get; } = new(StringComparer.Ordinal);

    /// <summary>Transcript path → offset after the last complete line read.</summary>
    public Dictionary<string, long> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>"yyyy-MM" (local) → ids of the responses counted in that month.</summary>
    public Dictionary<string, HashSet<string>> Seen { get; } = new(StringComparer.Ordinal);

    private static string DayKey(DateTime local) => local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string MonthKey(DateTime local) => local.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    /// <summary>
    /// Counts an entry unless it was counted before. Entries older than the previous month are
    /// ignored: their ids are no longer remembered, so they could not be told from duplicates.
    /// </summary>
    public bool Add(UsageEntry entry, TimeZoneInfo zone, DateTime nowLocal)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(entry.TimestampUtc, DateTimeKind.Utc), zone);
        var month = MonthKey(local);
        if (string.CompareOrdinal(month, MonthKey(nowLocal.AddMonths(-1))) < 0)
        {
            return false;
        }

        if (!Seen.TryGetValue(month, out var ids))
        {
            Seen[month] = ids = new HashSet<string>(StringComparer.Ordinal);
        }
        if (!ids.Add(entry.Id))
        {
            return false;
        }

        var day = DayKey(local);
        if (!Days.TryGetValue(day, out var models))
        {
            Days[day] = models = new Dictionary<string, TokenCounts>(StringComparer.Ordinal);
        }
        models[entry.Model] = models.GetValueOrDefault(entry.Model) + entry.Tokens;
        return true;
    }

    /// <summary>Forgets the ids of months before the previous one.</summary>
    public void Prune(DateTime nowLocal)
    {
        var oldest = MonthKey(nowLocal.AddMonths(-1));
        foreach (var month in Seen.Keys.Where(m => string.CompareOrdinal(m, oldest) < 0).ToList())
        {
            Seen.Remove(month);
        }
    }

    public CostSummary Summarize(DateTime nowLocal, PriceTable prices)
    {
        var today = DayKey(nowLocal);
        var monthPrefix = MonthKey(nowLocal) + "-";
        var days = new double[DateTime.DaysInMonth(nowLocal.Year, nowLocal.Month)];
        var unpricedDays = new bool[days.Length];
        var byModel = new Dictionary<string, (double Month, double Today, bool Priced)>(StringComparer.Ordinal);
        var unpriced = false;

        foreach (var (day, models) in Days)
        {
            if (!day.StartsWith(monthPrefix, StringComparison.Ordinal)
                || !int.TryParse(day.AsSpan(monthPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var dayOfMonth)
                || dayOfMonth < 1 || dayOfMonth > days.Length)
            {
                continue;
            }

            foreach (var (modelKey, tokens) in models)
            {
                var priced = prices.TryGet(modelKey, out var price);
                var cost = priced ? price.Cost(tokens) : 0;
                unpriced |= !priced;
                unpricedDays[dayOfMonth - 1] |= !priced;
                days[dayOfMonth - 1] += cost;

                // Price variants (fast mode, long prompts) are shown under their model
                var name = PriceTable.BaseName(modelKey);
                var sum = byModel.TryGetValue(name, out var existing) ? existing : (Month: 0d, Today: 0d, Priced: true);
                byModel[name] = (sum.Month + cost, sum.Today + (day == today ? cost : 0), sum.Priced && priced);
            }
        }

        var list = byModel
            .Select(p => new ModelCost(p.Key, p.Value.Month, p.Value.Today, p.Value.Priced))
            .OrderByDescending(m => m.Month)
            .ThenBy(m => m.Model, StringComparer.Ordinal)
            .ToList();
        return new CostSummary(DateOnly.FromDateTime(nowLocal), days[nowLocal.Day - 1], days.Sum(), unpriced, list, days, unpricedDays);
    }

    // ── Persistence ──

    /// <summary>Writes the ledger to a temporary file first and then swaps it in, so a crash never leaves half a file.</summary>
    public void Save(string path)
    {
        var temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", FormatVersion);

            writer.WriteStartObject("days");
            foreach (var (day, models) in Days.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                writer.WriteStartObject(day);
                foreach (var (model, t) in models)
                {
                    writer.WriteStartArray(model);
                    writer.WriteNumberValue(t.Input);
                    writer.WriteNumberValue(t.Output);
                    writer.WriteNumberValue(t.CacheWrite5m);
                    writer.WriteNumberValue(t.CacheWrite1h);
                    writer.WriteNumberValue(t.CacheRead);
                    writer.WriteNumberValue(t.WebSearches);
                    writer.WriteEndArray();
                }
                writer.WriteEndObject();
            }
            writer.WriteEndObject();

            writer.WriteStartObject("files");
            foreach (var (file, offset) in Files)
            {
                writer.WriteNumber(file, offset);
            }
            writer.WriteEndObject();

            writer.WriteStartObject("seen");
            foreach (var (month, ids) in Seen)
            {
                writer.WriteStartArray(month);
                foreach (var id in ids)
                {
                    writer.WriteStringValue(id);
                }
                writer.WriteEndArray();
            }
            writer.WriteEndObject();

            writer.WriteEndObject();
        }
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Loads a saved ledger; a missing, unreadable or foreign file yields an empty one (the next scan rebuilds it).</summary>
    public static CostLedger Load(string path)
    {
        var ledger = new CostLedger();
        try
        {
            if (!File.Exists(path))
            {
                return ledger;
            }
            using var stream = File.OpenRead(path);
            using var doc = JsonDocument.Parse(stream);
            var root = doc.RootElement;
            if (root.GetProperty("version").GetInt32() != FormatVersion)
            {
                return ledger;
            }

            foreach (var day in root.GetProperty("days").EnumerateObject())
            {
                var models = new Dictionary<string, TokenCounts>(StringComparer.Ordinal);
                foreach (var model in day.Value.EnumerateObject())
                {
                    var n = model.Value.EnumerateArray().Select(v => v.GetInt64()).ToArray();
                    models[model.Name] = new TokenCounts(n[0], n[1], n[2], n[3], n[4], n[5]);
                }
                ledger.Days[day.Name] = models;
            }
            foreach (var file in root.GetProperty("files").EnumerateObject())
            {
                ledger.Files[file.Name] = file.Value.GetInt64();
            }
            foreach (var month in root.GetProperty("seen").EnumerateObject())
            {
                ledger.Seen[month.Name] = new HashSet<string>(month.Value.EnumerateArray().Select(v => v.GetString()!), StringComparer.Ordinal);
            }
            return ledger;
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException
            or IndexOutOfRangeException or UnauthorizedAccessException or FormatException)
        {
            return new CostLedger();
        }
    }
}

/// <summary>Brings a ledger up to date with the transcript files below a folder.</summary>
public static class TranscriptScanner
{
    /// <summary>
    /// Reads what was added to the transcripts since the last scan. Returns true when the ledger changed.
    /// <paramref name="checkpoint"/> is called now and then during a long first scan, so progress can be saved.
    /// </summary>
    public static bool Scan(string root, CostLedger ledger, TimeZoneInfo zone, DateTime nowLocal, Action? checkpoint = null)
    {
        if (!Directory.Exists(root))
        {
            return false;
        }

        var changed = false;
        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var entries = new List<UsageEntry>();
        // Nothing older than the previous month is counted, so files untouched since then need no reading
        var oldest = new DateTime(nowLocal.Year, nowLocal.Month, 1).AddMonths(-1);
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        var sinceCheckpoint = 0;

        foreach (var path in Directory.EnumerateFiles(root, "*.jsonl", options))
        {
            present.Add(path);
            try
            {
                var info = new FileInfo(path);
                var length = info.Length;
                var offset = ledger.Files.GetValueOrDefault(path);
                if (length < offset)
                {
                    // The file was replaced by a shorter one: read it again, known responses are skipped
                    offset = 0;
                }
                if (length == offset && ledger.Files.ContainsKey(path))
                {
                    continue;
                }

                long newOffset;
                if (offset == 0 && info.LastWriteTime < oldest)
                {
                    newOffset = length;
                }
                else
                {
                    newOffset = TranscriptParser.ReadLines(path, offset, line =>
                    {
                        entries.Clear();
                        TranscriptParser.ParseLine(line, entries);
                        foreach (var entry in entries)
                        {
                            ledger.Add(entry, zone, nowLocal);
                        }
                    });
                }

                ledger.Files[path] = newOffset;
                changed = true;
                if (++sinceCheckpoint >= 50)
                {
                    sinceCheckpoint = 0;
                    checkpoint?.Invoke();
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Locked or just deleted: the next scan tries again from the stored offset
            }
        }

        foreach (var gone in ledger.Files.Keys.Where(f => !present.Contains(f)).ToList())
        {
            ledger.Files.Remove(gone);
            changed = true;
        }

        ledger.Prune(nowLocal);
        return changed;
    }
}
