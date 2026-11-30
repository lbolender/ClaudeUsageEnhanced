using ClaudeUsage.Cost;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ClaudeUsage.Pages;

/// <summary>Cost of the usage at API list prices: today, this month, per day and per model.</summary>
internal sealed class CostPage : ContentPage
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
            new CommandContextItem(new AnonymousCommand(() => _cost.RequestScan(force: true))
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
            return [new FormContent { TemplateJson = CostCard.Build(summary, SystemAccent.Current()), DataJson = "{}" }];
        }
        catch (Exception ex)
        {
            DebugLog.WriteLine($"CostPage: card build failed: {ex}");
            return [new MarkdownContent(summary == null ? "Calculating…" : CostFormat.HeaderLine(summary))];
        }
    }
}
