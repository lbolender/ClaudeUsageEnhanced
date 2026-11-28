using System.Globalization;

namespace ClaudeUsage.Cost;

/// <summary>
/// Keeps the cost ledger up to date in the background and hands out the current summary.
/// Scans never run on the caller's thread, so opening the flyout never waits for one.
/// </summary>
internal sealed class CostService
{
    private const int MinScanSeconds = 170;      // in step with the usage polling
    private const int ForcedMinScanSeconds = 20; // a manual refresh
    private static readonly TimeSpan PriceCacheMaxAge = TimeSpan.FromHours(6);

    private readonly string _ledgerPath;
    private readonly string _transcriptRoot;
    private readonly string _claudeJsonPath;
    private readonly Lock _lock = new();
    private readonly CostLedger _ledger;
    private PriceTable _prices = new();
    private DateTime _pricesReadAt = DateTime.MinValue;
    private DateTime _lastScan = DateTime.MinValue;
    private int _scanning;
    private volatile CostSummary? _summary;

    /// <summary>Raised after a scan changed the totals, and once when the first scan has finished.</summary>
    public event Action? Updated;

    public CostService(string ledgerPath)
    {
        _ledgerPath = ledgerPath;
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        _transcriptRoot = Path.Combine(profile, ".claude", "projects");
        _claudeJsonPath = Path.Combine(profile, ".claude.json");

        _ledger = CostLedger.Load(ledgerPath);
        // A saved ledger gives numbers right away; the first scan only has to add what is new
        if (_ledger.Files.Count > 0)
        {
            _summary = _ledger.Summarize(DateTime.Now, _prices);
        }
        RequestScan();
    }

    /// <summary>Current totals; null until the very first scan has finished.</summary>
    public CostSummary? Summary
    {
        get
        {
            var summary = _summary;
            // After midnight the cached summary still describes yesterday
            if (summary != null && summary.Day != DateOnly.FromDateTime(DateTime.Now) && _lock.TryEnter())
            {
                try
                {
                    _summary = summary = _ledger.Summarize(DateTime.Now, _prices);
                }
                finally
                {
                    _lock.Exit();
                }
            }
            return summary;
        }
    }

    /// <summary>Starts a background scan unless one is running or the last one is recent.</summary>
    public void RequestScan(bool force = false)
    {
        var minAge = force ? ForcedMinScanSeconds : MinScanSeconds;
        if ((DateTime.UtcNow - _lastScan).TotalSeconds < minAge || Interlocked.Exchange(ref _scanning, 1) == 1)
        {
            return;
        }

        _ = Task.Run(() =>
        {
            try
            {
                Scan();
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"Cost: scan failed: {ex}");
            }
            finally
            {
                _lastScan = DateTime.UtcNow;
                Interlocked.Exchange(ref _scanning, 0);
            }
        });
    }

    private void Scan()
    {
        var started = DateTime.UtcNow;
        bool changed;
        var before = _summary;
        CostSummary after;
        lock (_lock)
        {
            if (DateTime.UtcNow - _pricesReadAt > PriceCacheMaxAge)
            {
                _prices = new PriceTable(PriceTable.ReadClaudeCodeCache(_claudeJsonPath));
                _pricesReadAt = DateTime.UtcNow;
            }

            var now = DateTime.Now;
            changed = TranscriptScanner.Scan(_transcriptRoot, _ledger, TimeZoneInfo.Local, now);
            if (changed)
            {
                try
                {
                    _ledger.Save(_ledgerPath);
                }
                catch (Exception ex)
                {
                    DebugLog.WriteLine($"Cost: saving the ledger failed: {ex.GetType().Name}: {ex.Message}");
                }
            }
            _summary = after = _ledger.Summarize(now, _prices);
        }

        DebugLog.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Cost: scan took {(DateTime.UtcNow - started).TotalSeconds:F1}s, changed={changed}, today={after.Today:F2}, month={after.Month:F2}, unpriced={after.HasUnpriced}"));

        if (before == null || before.Today != after.Today || before.Month != after.Month || before.Day != after.Day)
        {
            try
            {
                Updated?.Invoke();
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"Cost: Updated handler failed: {ex}");
            }
        }
    }
}

/// <summary>Dollar amounts as the UI shows them.</summary>
internal static class CostFormat
{
    /// <summary>"$0.42", "$12.40", "$318", "$3,136", "$12.3k".</summary>
    public static string Money(double amount) => amount switch
    {
        >= 10_000 => "$" + (amount / 1000).ToString("0.0", CultureInfo.InvariantCulture) + "k",
        >= 100 => "$" + amount.ToString("#,0", CultureInfo.InvariantCulture),
        _ => "$" + amount.ToString("0.00", CultureInfo.InvariantCulture),
    };

    /// <summary>Totals that miss an unpriced model are a lower bound and say so.</summary>
    public static string Money(double amount, bool lowerBound) => (lowerBound ? "≥ " : "") + Money(amount);

    /// <summary>The line in the flyout header, e.g. "API value · today $12.40 · Nov $318".</summary>
    public static string HeaderLine(CostSummary? summary) => summary == null
        ? "API value · calculating…"
        : $"API value · today {Money(summary.Today, summary.HasUnpriced)} · {MonthName(summary.Day)} {Money(summary.Month, summary.HasUnpriced)}";

    public static string MonthName(DateOnly day, string format = "MMM") => day.ToString(format, CultureInfo.InvariantCulture);
}
