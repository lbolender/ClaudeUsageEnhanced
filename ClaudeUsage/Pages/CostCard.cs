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
    private const int ChartWidth = 730;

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
                Image(UsageGraphics.Columns(ChartWidth, 40, summary.Days, summary.Day.Day - 1, color), ChartWidth, 40),
                SetSpacing(ColumnSet(null,
                    Col("stretch", Text(first.ToString("MMM d", CultureInfo.InvariantCulture), "small", subtle: true)),
                    Col("stretch", Text(last.ToString("MMM d", CultureInfo.InvariantCulture), "small", subtle: true, align: "right"))), "small")),
        };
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
                Col("150px", Text(row.Name, "default")),
                VCenter(Col("stretch", Image(UsageGraphics.Bar(340, 6, share, low: false, color), 340, 6)), "large"),
                Col("110px", Text(CostFormat.Money(row.Month), "default", bold: true, align: "right")),
                Col("90px", Text(row.Today > 0 ? CostFormat.Money(row.Today) + " today" : "", "small", subtle: true, align: "right")));
            if (index == 0)
            {
                line["separator"] = true;
            }
            return (JsonNode)line;
        });
    }
}
