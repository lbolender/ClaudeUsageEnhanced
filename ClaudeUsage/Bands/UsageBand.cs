using System.Globalization;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;
using ClaudeUsage.Cost;
using ClaudeUsage.History;
using ClaudeUsage.Host;
using ClaudeUsage.Pages;

namespace ClaudeUsage.Bands;

internal sealed class UsageBand
{
    private readonly UsageClient _client;
    private readonly UsageSettings _settings;
    private readonly UsageHistory _history;
    private readonly CostService _cost;
    private readonly LiveDockList _dockList;
    private readonly CommandItem _dockItem;
    private readonly LiveListItem _sessionItem;
    private readonly LiveListItem _weeklyItem;
    private readonly LiveListItem _modelItem;
    private readonly LiveListItem _costItem;
    // Starts visible: if the host ignores a later Items change, a plan without a model limit
    // merely keeps a "—" item instead of a plan with one never getting it
    private bool _modelVisible = true;
    private bool _costVisible;

    public ICommandItem DockItem => _dockItem;
    public int RefreshSeconds => 30;

    public UsageBand(UsageClient client, UsagePage page, CostPage costPage, UsageSettings settings, UsageHistory history, CostService cost)
    {
        _client = client;
        _settings = settings;
        _history = history;
        _cost = cost;
        _sessionItem = new LiveListItem(page);
        _weeklyItem = new LiveListItem(page);
        _modelItem = new LiveListItem(page) { Title = "—" };
        _costItem = new LiveListItem(costPage)
        {
            Title = "…",
            Subtitle = "today · API value",
            Icon = IconHelpers.FromRelativePaths("Assets\\icons\\cost-light.svg", "Assets\\icons\\cost-dark.svg"),
        };
        _costVisible = settings.DockCost;
        _dockList = new LiveDockList(Items(), "claudeusage.dock.usage", "Claude Usage");
        _dockItem = new CommandItem(_dockList) { Title = "Claude Usage" };
        _client.Updated += Render;
        _cost.Updated += RenderCost;
        // A different icon set applies immediately; the icon keys include the set, so a re-render swaps them
        _settings.Changed += () => _ = RefreshAsync();
        _ = RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        // Also the heartbeat of the cost scan; it limits itself to one scan every few minutes
        _cost.RequestScan();
        RenderCost();
        try
        {
            Render(await _client.GetAsync());
        }
        catch
        {
            SetText(_sessionItem, "Claude —", "error fetching usage");
            SetText(_weeklyItem, "—", "error fetching usage");
            SetText(_modelItem, "—", "error fetching usage");
            ApplyIcons(sessionLow: false, weeklyLow: false, modelLow: false);
        }
    }

    private void Render(UsageResult result)
    {
        if (result.Snapshot == null)
        {
            var failure = DescribeFailure(result, verbose: true);
            SetText(_sessionItem, "Claude —", failure);
            SetText(_weeklyItem, "—", failure);
            SetText(_modelItem, "—", failure);
            ApplyIcons(sessionLow: false, weeklyLow: false, modelLow: false);
            return;
        }

        var snapshot = result.Snapshot;
        var sessionLeft = (int)Math.Round(snapshot.SessionLeftPercent);
        var weeklyLeft = (int)Math.Round(snapshot.WeeklyLeftPercent);
        var model = snapshot.DockModelLimit;

        if (result.IsStale)
        {
            // Keep the last known values visible, but make clear they are outdated
            var fetchedLocal = snapshot.FetchedAt.ToLocalTime();
            var stale = $"stale {fetchedLocal:HH:mm} · {DescribeFailure(result, verbose: false)}";
            SetText(_sessionItem, $"{sessionLeft}%", stale);
            SetText(_weeklyItem, $"{weeklyLeft}%", stale);
            SetText(_modelItem, model != null ? $"{model.PercentLeft}%" : "—", stale);
            ApplyIcons(sessionLow: false, weeklyLow: false, modelLow: false);
            return;
        }

        // A limit projected to run dry before its reset warns like one that is nearly used up
        var now = DateTime.UtcNow;
        var sessionRunsOut = RunsOut(UsageHistory.SessionKey, now);
        var weeklyRunsOut = RunsOut(UsageHistory.WeekKey, now);
        var modelRunsOut = model != null ? RunsOut(UsageHistory.ModelKey(model.ModelDisplayName!), now) : null;

        SetText(_sessionItem, $"{sessionLeft}%", "5h · " + (sessionRunsOut ?? $"resets {FormatReset(snapshot.SessionResetsAt, "HH:mm")}"));
        SetText(_weeklyItem, $"{weeklyLeft}%", "week · " + (weeklyRunsOut ?? $"resets {FormatReset(snapshot.WeeklyResetsAt, "ddd HH:mm")}"));

        // Only a fresh snapshot decides whether the plan has a model limit; failures keep the last state
        SetVisible(model != null, _settings.DockCost);
        if (model != null)
        {
            SetText(_modelItem, $"{model.PercentLeft}%",
                $"{model.ModelDisplayName} week · " + (modelRunsOut ?? $"resets {FormatReset(model.ResetsAt, "ddd HH:mm")}"));
        }

        ApplyIcons(
            sessionLow: UsageCard.IsLow(sessionLeft) || sessionRunsOut != null,
            weeklyLow: UsageCard.IsLow(weeklyLeft) || weeklyRunsOut != null,
            modelLow: model != null && (UsageCard.IsLow(model.PercentLeft) || modelRunsOut != null));
    }

    // "runs out 15:50" when the limit is projected to run dry before its reset, otherwise null
    private string? RunsOut(string key, DateTime now)
    {
        var pace = _history.GetView(key, now)?.Pace;
        return pace?.Verdict == PaceVerdict.RunsOut ? "runs out " + UsageCard.FormatRunsOut(pace.RunsOutAt) : null;
    }

    private void RenderCost()
    {
        SetVisible(_modelVisible, _settings.DockCost);
        var summary = _cost.Summary;
        SetText(_costItem,
            summary != null ? CostFormat.Money(summary.Today, summary.HasUnpriced) : "…",
            summary != null ? "today · API value" : "calculating API value");
    }

    private static string FormatReset(DateTime? resetsAtUtc, string format) =>
        resetsAtUtc?.ToLocalTime().ToString(format, CultureInfo.InvariantCulture) ?? "—";

    private static string DescribeFailure(UsageResult result, bool verbose) => result.Reason switch
    {
        UsageFailureReason.NoCredentials => "sign in to Claude Code",
        UsageFailureReason.TokenExpired => verbose ? "open Claude Code to refresh login" : "open Claude Code",
        UsageFailureReason.HttpError when result.HttpStatusCode == 429 =>
            verbose && result.RetryAt != null ? $"rate limited · retry {result.RetryAt.Value.ToLocalTime():HH:mm}" : "rate limited",
        UsageFailureReason.HttpError => $"API error {result.HttpStatusCode}",
        UsageFailureReason.NetworkError => "offline",
        UsageFailureReason.ParseError => "parse error",
        _ => "error fetching usage"
    };

    // Only assign changed values, so CmdPal is not asked to redraw identical text every tick
    private static void SetText(ListItem item, string title, string subtitle)
    {
        if (item.Title != title)
        {
            item.Title = title;
        }
        if (item.Subtitle != subtitle)
        {
            item.Subtitle = subtitle;
        }
    }

    private string? _sessionIconKey;
    private string? _weeklyIconKey;
    private string? _modelIconKey;
    private readonly Lock _itemsLock = new();

    private IListItem[] Items()
    {
        var items = new List<IListItem> { _sessionItem, _weeklyItem };
        if (_modelVisible)
        {
            items.Add(_modelItem);
        }
        if (_costVisible)
        {
            items.Add(_costItem);
        }
        return items.ToArray();
    }

    // Reassign the band's items only when an optional item appears or disappears, never per tick
    private void SetVisible(bool model, bool cost)
    {
        lock (_itemsLock)
        {
            if (model == _modelVisible && cost == _costVisible)
            {
                return;
            }
            _modelVisible = model;
            _costVisible = cost;
            _dockList.SetItems(Items());
        }
    }

    private void ApplyIcons(bool sessionLow, bool weeklyLow, bool modelLow)
    {
        var classic = _settings.ClassicDockIcons;
        BandIcons.Apply(_sessionItem, ref _sessionIconKey, sessionLow ? BandIcons.SessionLow : BandIcons.Session, classic);
        BandIcons.Apply(_weeklyItem, ref _weeklyIconKey, weeklyLow ? BandIcons.WeekLow : BandIcons.Week, classic);
        BandIcons.Apply(_modelItem, ref _modelIconKey, modelLow ? BandIcons.ModelLow : BandIcons.Model, classic);
    }
}
