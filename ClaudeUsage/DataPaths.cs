using ClaudeUsage.History;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ClaudeUsage;

/// <summary>Where the extension keeps its own data: next to its settings file.</summary>
internal static class DataPaths
{
    public static string Folder { get; } = Resolve();

    public static string History => Path.Combine(Folder, "history.jsonl");

    public static string CostLedger => Path.Combine(Folder, "cost-ledger.json");

    private static string Resolve()
    {
        string folder;
        try
        {
            folder = Utilities.BaseSettingsPath("ClaudeUsage");
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex)
        {
            folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClaudeUsage");
            DebugLog.WriteLine($"DataPaths: settings folder unavailable ({ex.GetType().Name}: {ex.Message}), using {folder}");
            try
            {
                Directory.CreateDirectory(folder);
            }
            catch (Exception inner)
            {
                DebugLog.WriteLine($"DataPaths: cannot create {folder}: {inner.GetType().Name}: {inner.Message}");
            }
        }
        DebugLog.WriteLine($"DataPaths: data folder is {folder}");
        return folder;
    }
}

/// <summary>Feeds usage snapshots into the history.</summary>
internal static class HistoryRecorder
{
    public static void Record(UsageHistory history, UsageResult result)
    {
        // Failures carry the last good snapshot again; only a fresh one is a new reading
        if (result.Reason != UsageFailureReason.Ok || result.Snapshot is not { } snapshot)
        {
            return;
        }

        history.Record(UsageHistory.SessionKey, snapshot.FetchedAt, 100 - snapshot.SessionLeftPercent, snapshot.SessionResetsAt);
        history.Record(UsageHistory.WeekKey, snapshot.FetchedAt, 100 - snapshot.WeeklyLeftPercent, snapshot.WeeklyResetsAt);
        foreach (var limit in snapshot.ModelLimits)
        {
            history.Record(UsageHistory.ModelKey(limit.ModelDisplayName!), snapshot.FetchedAt, limit.PercentUsed, limit.ResetsAt);
        }
    }
}
