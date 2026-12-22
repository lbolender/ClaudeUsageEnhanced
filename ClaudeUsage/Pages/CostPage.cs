using ClaudeUsage.Cost;
using ClaudeUsage.Host;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ClaudeUsage.Pages;

/// <summary>Cost of the usage at API list prices: today, this month, per day and per model.</summary>
internal sealed partial class CostPage : LiveContentPage
{
    private readonly CostService _cost;
    private DateTime _drawnAt = DateTime.MinValue;

    public CostPage(CostService cost)
    {
        _cost = cost;
        Id = "claudeusage.page.cost";
        Name = "Cost details";
        Title = "Claude usage at API prices";
        Icon = IconHelpers.FromRelativePaths("Assets\\icons\\cost-light.svg", "Assets\\icons\\cost-dark.svg");
        Commands =
        [
            new CommandContextItem(new AnonymousCommand(Refresh)
            {
                Name = "Refresh",
                Icon = new IconInfo(""),
                Result = CommandResult.KeepOpen(),
            }),
        ];
        // A finished scan redraws the page while it is likely open; Updated only fires when the totals changed
        _cost.Updated += () =>
        {
            if (DateTime.UtcNow - _drawnAt <= UsagePage.RedrawWindow)
            {
                RaiseItemsChanged(0);
            }
        };
    }

    public override IContent[] GetContent()
    {
        _drawnAt = DateTime.UtcNow;
        _cost.RequestScan();
        var summary = _cost.Summary;
        try
        {
            return [new CostForm(Refresh) { TemplateJson = CostCard.Build(summary, SystemAccent.Current()), DataJson = "{}" }];
        }
        catch (Exception ex)
        {
            DebugLog.WriteLine($"CostPage: card build failed: {ex}");
            return [new MarkdownContent(summary == null ? "Calculating…" : CostFormat.HeaderLine(summary))];
        }
    }

    private void Refresh() => _cost.RequestScan(force: true);

    /// <summary>
    /// The day columns carry a select action for their tooltip, which makes them focusable. The host
    /// focuses the first of them when the page opens, so Enter fires that action instead of the
    /// Refresh command; the action therefore refreshes too, and Enter keeps doing what the bar says.
    /// </summary>
    private sealed class CostForm(Action refresh) : FormContent
    {
        public override ICommandResult SubmitForm(string inputs, string data)
        {
            refresh();
            return CommandResult.KeepOpen();
        }
    }
}
