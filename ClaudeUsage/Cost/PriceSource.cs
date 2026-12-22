namespace ClaudeUsage.Cost;

/// <summary>
/// Prices a ledger and decides when the price table Claude Code caches is read again: every few
/// hours, and at once when a model has no price. A Claude Code update can bring a new model while
/// the extension keeps running; without the second rule its usage would count as $0 for hours.
/// </summary>
public sealed class PriceSource(string claudeJsonPath)
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(6);

    private DateTime _readAt = DateTime.MinValue;

    /// <summary>The prices as last read; only the built-in ones before the first <see cref="Summarize"/>.</summary>
    public PriceTable Current { get; private set; } = new();

    public CostSummary Summarize(CostLedger ledger, DateTime nowLocal, DateTime nowUtc)
    {
        var fresh = nowUtc - _readAt > MaxAge;
        if (fresh)
        {
            Read(nowUtc);
        }

        var summary = ledger.Summarize(nowLocal, Current);
        if (summary.HasUnpriced && !fresh)
        {
            Read(nowUtc);
            summary = ledger.Summarize(nowLocal, Current);
        }
        return summary;
    }

    private void Read(DateTime nowUtc)
    {
        Current = new PriceTable(PriceTable.ReadClaudeCodeCache(claudeJsonPath));
        _readAt = nowUtc;
    }
}
