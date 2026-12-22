using ClaudeUsage.Cost;
using ClaudeUsage.History;
using ClaudeUsage.Host;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ClaudeUsage.Pages;

internal sealed partial class UsagePage : LiveContentPage
{
    private readonly UsageClient _client;
    private readonly UsageSettings _settings;
    private readonly UsageHistory _history;
    private readonly CostService _cost;
    // What the last GetContent drew; an update that would draw the same is not passed on to the host
    private string? _shown;
    private volatile bool _building;
    private DateTime _drawnAt = DateTime.MinValue;

    /// <summary>
    /// The host does not say when a page is closed. A page therefore only asks for a redraw for a
    /// while after it was last drawn: an open page renews this with every redraw, a closed one
    /// falls silent, so the host is not poked for a page nobody is looking at.
    /// </summary>
    internal static readonly TimeSpan RedrawWindow = TimeSpan.FromMinutes(15);

    public UsagePage(UsageClient client, UsageSettings settings, UsageHistory history, CostService cost, CostPage costPage)
    {
        _client = client;
        _settings = settings;
        _history = history;
        _cost = cost;
        Id = "claudeusage.page.usage";
        Name = "Claude Usage";
        Title = "Claude usage stats";
        Icon = IconHelpers.FromRelativePath("Assets\\icons\\claude-filled.svg");
        // Refresh lives in the host's command bar: a card in the page body costs height the host window does not have
        Commands =
        [
            new CommandContextItem(new AnonymousCommand(RefreshNow)
            {
                Name = "Refresh",
                Icon = new IconInfo(""),
                Result = CommandResult.KeepOpen(),
            }),
            new CommandContextItem(costPage) { Title = "Cost details" },
        ];

        // An open flyout follows new readings and finished cost scans on its own
        _client.Updated += result => RedrawIfChanged(result);
        _cost.Updated += () => RedrawIfChanged(null);
    }

    public override IContent[] GetContent()
    {
        UsageResult result;
        _building = true;
        try
        {
            result = _client.GetAsync(force: false).Result;
        }
        catch
        {
            result = new UsageResult(UsageFailureReason.ParseError);
        }
        finally
        {
            _building = false;
        }

        _lastResult = result;
        _drawnAt = DateTime.UtcNow;
        _cost.RequestScan();
        var costLine = CostFormat.HeaderLine(_cost.Summary);
        _shown = Signature(result, costLine);

        // The layout is read on every open, so a changed setting applies without a restart
        string template;
        try
        {
            template = UsageCard.Build(result, _settings.Layout, _history, costLine, SystemAccent.Current(), _settings.ChartPrevious);
        }
        catch (Exception ex)
        {
            DebugLog.WriteLine($"UsagePage: card build failed: {ex}");
            return [new MarkdownContent(UsageCard.DescribeFailure(result))];
        }

        return [new FormContent { TemplateJson = template, DataJson = "{}" }];
    }

    private UsageResult? _lastResult;

    // GetContent fetches itself, and a fetch raises Updated: without the comparison (and the guard
    // for the fetch GetContent is waiting on) a failing fetch would redraw the page in a loop
    private void RedrawIfChanged(UsageResult? result)
    {
        if (_building)
        {
            return;
        }
        result ??= _lastResult;
        if (result == null || _shown == null || DateTime.UtcNow - _drawnAt > RedrawWindow)
        {
            return;
        }
        if (Signature(result, CostFormat.HeaderLine(_cost.Summary)) != _shown)
        {
            RaiseItemsChanged(0);
        }
    }

    private static string Signature(UsageResult result, string costLine) =>
        $"{result.Reason}|{result.HttpStatusCode}|{result.Snapshot?.FetchedAt.Ticks}|{costLine}";

    // Fetch in the background so the command returns immediately; the host re-calls GetContent afterwards
    private void RefreshNow() => _ = Task.Run(async () =>
    {
        _cost.RequestScan(force: true);
        try
        {
            await _client.GetAsync(force: true);
        }
        catch { /* GetContent reports the failure */ }
        RaiseItemsChanged(0);
    });
}
