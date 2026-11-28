using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;
using ClaudeUsage.Bands;
using ClaudeUsage.Cost;
using ClaudeUsage.History;
using ClaudeUsage.Pages;

namespace ClaudeUsage;

public sealed partial class ClaudeUsageCommandsProvider : CommandProvider
{
    private readonly UsageClient _client = new();
    private readonly UsageSettings _settings = new();
    private readonly UsageHistory _history;
    private readonly CostService _cost;
    private readonly UsagePage _usagePage;
    private readonly CostPage _costPage;
    private readonly UsageBand _usageBand;
    private readonly Timer _refreshTimer;

    public ClaudeUsageCommandsProvider()
    {
        Id = "ClaudeUsage";
        DisplayName = "ClaudeUsage";
        Icon = IconHelpers.FromRelativePath("Assets\\icons\\claude-filled.svg");
        // Flyout layout, dock icon set and the cost dock item, shown under the extension in CmdPal settings
        Settings = _settings.Settings;

        // The history subscribes first, so the page and the band already see a new reading in it
        _history = new UsageHistory(DataPaths.History, DebugLog.WriteLine);
        _client.Updated += result => HistoryRecorder.Record(_history, result);
        _cost = new CostService(DataPaths.CostLedger);

        _costPage = new CostPage(_cost);
        _usagePage = new UsagePage(_client, _settings, _history, _cost, _costPage);
        _usageBand = new UsageBand(_client, _usagePage, _costPage, _settings, _history, _cost);

        // Redraw band every 30 seconds; UsageClient serves from cache and hits the API at most every 3 minutes.
        // The band items push their own property changes to CmdPal. RaiseItemsChanged here would make the
        // host reload all top-level items and visibly redraw the whole dock on every tick.
        _refreshTimer = new Timer(_ => _ = _usageBand.RefreshAsync(), null,
            TimeSpan.FromSeconds(_usageBand.RefreshSeconds), TimeSpan.FromSeconds(_usageBand.RefreshSeconds));
    }

    public override ICommandItem[] TopLevelCommands() =>
    [
        new CommandItem(_usagePage) { Title = "Claude usage", Icon = IconHelpers.FromRelativePath("Assets\\icons\\claude-filled.svg") },
        new CommandItem(_costPage) { Title = "Claude usage at API prices", Icon = IconHelpers.FromRelativePaths("Assets\\icons\\cost-light.svg", "Assets\\icons\\cost-dark.svg") },
    ];

    public override ICommandItem[]? GetDockBands()
    {
        return [_usageBand.DockItem];
    }
}
