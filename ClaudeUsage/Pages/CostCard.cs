using System.Globalization;
using System.Text.Json.Nodes;
using ClaudeUsage.Cost;
using static ClaudeUsage.Pages.UsageCard;

namespace ClaudeUsage.Pages;

/// <summary>
/// Builds the Adaptive Card of the cost page: what the usage of today and of this month would
/// have cost at API list prices, the cost of each day and the split by model.
/// </summary>
internal static class CostCard
{
    // The page has room for this many model lines; the cheapest ones are summed up as "Other"
    private const int MaxModelRows = 4;
    private const int ChartWidth = UsageCard.ContentWidth;
    private const int ChartHeight = 128;
    // What the text columns of a model line and the gaps between them leave of the flyout's width
    private const int BarWidth = UsageCard.ContentWidth - 132 - 68 - 88 - 32;

    /// <param name="color">Series color of the columns and bars (see <see cref="SystemAccent"/>).</param>
    public static string Build(CostSummary? summary, string color = UsageGraphics.Fill)
    {
        var body = new JsonArray();

        if (summary == null)
        {
            body.Add(Text("Reading the Claude Code transcripts for the first time. This can take a minute.", "default", subtle: true, wrap: true));
        }
        else
        {
            body.Add(Totals(summary));
            body.Add(Days(summary, color));
            foreach (var row in Models(summary, color))
            {
                body.Add(row);
            }
        }

        return new JsonObject
        {
            ["type"] = "AdaptiveCard",
            ["$schema"] = "http://adaptivecards.io/schemas/adaptive-card.json",
            ["version"] = "1.5",
            ["body"] = body,
        }.ToJsonString();
    }

    // Today, the month so far, and where the month ends at the average of the days so far
    private static JsonObject Totals(CostSummary summary)
    {
        var daysInMonth = summary.Days.Count;
        var forecast = summary.Month / summary.Day.Day * daysInMonth;
        var month = CostFormat.MonthName(summary.Day, "MMMM");
        return ColumnSet(null,
            Col("stretch", Figure("Today", summary.Today, summary.HasUnpriced)),
            Col("stretch", Figure(month, summary.Month, summary.HasUnpriced)),
            Col("stretch", Figure($"{month} at this rate", forecast, summary.HasUnpriced)));
    }

    private static JsonNode[] Figure(string label, double amount, bool lowerBound) =>
    [
        Text(label, "small", subtle: true),
        Text(CostFormat.Money(amount, lowerBound), "extraLarge", bold: true, spacing: "none"),
    ];

    // One column per day of the month, labeled at both ends
    private static JsonObject Days(CostSummary summary, string color)
    {
        var first = new DateOnly(summary.Day.Year, summary.Day.Month, 1);
        var last = new DateOnly(summary.Day.Year, summary.Day.Month, summary.Days.Count);
        return new JsonObject
        {
            ["type"] = "Container",
            ["spacing"] = "medium",
            ["items"] = new JsonArray(
                DayColumns(summary, color),
                SetSpacing(ColumnSet(null,
                    Col("stretch", Text(first.ToString("MMM d", CultureInfo.InvariantCulture), "small", subtle: true)),
                    Col("stretch", Text(last.ToString("MMM d", CultureInfo.InvariantCulture), "small", subtle: true, align: "right"))), "small")),
        };
    }

    // Each day is a column of its own: hovering one shows its cost as a tooltip. The host shows the
    // tooltip of a select action; the action itself (a submit) refreshes like Enter, see CostPage.
    private static JsonObject DayColumns(CostSummary summary, string color)
    {
        var today = summary.Day.Day - 1;
        var max = summary.Days.Count > 0 ? summary.Days.Max() : 0;
        var imageWidth = ChartWidth / Math.Max(1, summary.Days.Count);
        var columns = summary.Days.Select((value, index) =>
        {
            var image = Image(UsageGraphics.DayColumn(imageWidth, ChartHeight, value, max, index == today, index <= today, color), imageWidth, ChartHeight);
            image["horizontalAlignment"] = "center";
            var column = SetSpacing(Col("stretch", image), "none");
            if (index <= today)
            {
                var date = new DateOnly(summary.Day.Year, summary.Day.Month, index + 1);
                var text = (index == today ? "Today" : date.ToString("ddd, MMM d", CultureInfo.InvariantCulture))
                    + " · " + CostFormat.Money(value, summary.UnpricedDays[index]);
                column["selectAction"] = new JsonObject
                {
                    ["type"] = "Action.Submit",
                    ["title"] = text,
                    ["tooltip"] = text,
                    ["data"] = new JsonObject { ["day"] = index + 1 },
                };
            }
            return column;
        });
        return ColumnSet(null, columns.ToArray());
    }

    private static IEnumerable<JsonNode> Models(CostSummary summary, string color)
    {
        var rows = summary.Models.Select(m => (Name: PriceTable.DisplayName(m.Model) + (m.Priced ? "" : " (no price)"), m.Month, m.Today)).ToList();
        if (rows.Count > MaxModelRows)
        {
            var rest = rows.Skip(MaxModelRows - 1).ToList();
            rows = rows.Take(MaxModelRows - 1).Append(("Other", rest.Sum(r => r.Month), rest.Sum(r => r.Today))).ToList();
        }

        var largest = rows.Count > 0 ? rows.Max(r => r.Month) : 0;
        return rows.Select((row, index) =>
        {
            var share = largest > 0 ? (int)Math.Round(row.Month / largest * 100) : 0;
            var line = ColumnSet(index == 0 ? "medium" : "small",
                Col("132px", Text(row.Name, "default")),
                VCenter(Col("stretch", BarImage(BarWidth, 6, share, low: false, color)), "medium"),
                Col("68px", Text(CostFormat.Money(row.Month), "default", bold: true, align: "right")),
                Col("88px", Text(row.Today > 0 ? CostFormat.Money(row.Today) + " today" : "", "small", subtle: true, align: "right")));
            if (index == 0)
            {
                line["separator"] = true;
            }
            return (JsonNode)line;
        });
    }
}
