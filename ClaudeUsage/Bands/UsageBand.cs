using System.Globalization;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;
using ClaudeUsage.Pages;

namespace ClaudeUsage.Bands;

internal sealed class UsageBand
{
    private readonly UsageClient _client;
    private readonly UsageSettings _settings;
    private readonly WrappedDockItem _dockItem;
    private readonly ListItem _sessionItem;
    private readonly ListItem _weeklyItem;
    private readonly ListItem _modelItem;
    // Starts visible: if the host ignores a later Items change, a plan without a model limit
    // merely keeps a "—" item instead of a plan with one never getting it
    private bool _modelVisible = true;

    public WrappedDockItem DockItem => _dockItem;
    public int RefreshSeconds => 30;

    public UsageBand(UsageClient client, UsagePage page, UsageSettings settings)
    {
        _client = client;
        _settings = settings;
        _sessionItem = new ListItem(page);
        _weeklyItem = new ListItem(page);
        _modelItem = new ListItem(page) { Title = "—" };
        _dockItem = new WrappedDockItem([_sessionItem, _weeklyItem, _modelItem], "claudeusage.dock.usage", "Claude Usage");
        _client.Updated += Render;
        // A different icon set applies immediately; the icon keys include the set, so a re-render swaps them
        _settings.Changed += () => _ = RefreshAsync();
        _ = RefreshAsync();
    }

    public async Task RefreshAsync()
    {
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

        SetText(_sessionItem, $"{sessionLeft}%", $"5h · resets {FormatReset(snapshot.SessionResetsAt, "HH:mm")}");
        SetText(_weeklyItem, $"{weeklyLeft}%", $"week · resets {FormatReset(snapshot.WeeklyResetsAt, "ddd HH:mm")}");

        // Only a fresh snapshot decides whether the plan has a model limit; failures keep the last state
        SetModelVisible(model != null);
        if (model != null)
        {
            SetText(_modelItem, $"{model.PercentLeft}%",
                $"{model.ModelDisplayName} week · resets {FormatReset(model.ResetsAt, "ddd HH:mm")}");
        }

        ApplyIcons(
            sessionLow: UsageCard.IsLow(sessionLeft),
            weeklyLow: UsageCard.IsLow(weeklyLeft),
            modelLow: model != null && UsageCard.IsLow(model.PercentLeft));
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

    // Reassign the band's items only when the model limit appears or disappears, never per tick
    private void SetModelVisible(bool visible)
    {
        if (visible == _modelVisible)
        {
            return;
        }
        _modelVisible = visible;
        _dockItem.Items = visible ? [_sessionItem, _weeklyItem, _modelItem] : [_sessionItem, _weeklyItem];
    }

    private void ApplyIcons(bool sessionLow, bool weeklyLow, bool modelLow)
    {
        var classic = _settings.ClassicDockIcons;
        BandIcons.Apply(_sessionItem, ref _sessionIconKey, sessionLow ? BandIcons.SessionLow : BandIcons.Session, classic);
        BandIcons.Apply(_weeklyItem, ref _weeklyIconKey, weeklyLow ? BandIcons.WeekLow : BandIcons.Week, classic);
        BandIcons.Apply(_modelItem, ref _modelIconKey, modelLow ? BandIcons.ModelLow : BandIcons.Model, classic);
    }
}
