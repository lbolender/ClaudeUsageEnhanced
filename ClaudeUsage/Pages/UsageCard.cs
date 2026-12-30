using System.Globalization;
using System.Text.Json.Nodes;
using ClaudeUsage.History;

namespace ClaudeUsage.Pages;

/// <summary>
/// Builds the Adaptive Card of the usage flyout in one of five layouts (docs/design/handoff):
/// pace (default), rows (B), tiles (A), rings (C) and focus (D). Text always comes from host text
/// styles; charts, bars, rings and symbols are SVG images from <see cref="UsageGraphics"/>.
/// </summary>
internal static class UsageCard
{
    /// <summary>
    /// Width a card has in the dock flyout: Command Palette (since PowerToys 0.103) gives the page a fixed 498 px
    /// column, less the insets of the page and the card. The card may be up to about 420 px high before
    /// the page scrolls. Opened from the palette window it is wider, so nothing may rely on this width.
    /// </summary>
    internal const int ContentWidth = 450;

    // Label column: the longest label with the warning triangle behind it
    private const int LabelWidth = 140;

    // Inner padding of a tile on each side, and the gaps between columns (host config of Command Palette)
    private const int TilePadding = 12;
    private const int DefaultGap = 8;
    private const int MediumGap = 16;

    /// <summary>A limit counts as running low below this many percent left.</summary>
    public const int LowThreshold = 20;

    public static bool IsLow(int percentLeft) => percentLeft < LowThreshold;

    private sealed record Limit(string Key, string Label, int PercentLeft, DateTime? ResetsAt, string ResetFormat)
    {
        public bool Low => IsLow(PercentLeft);

        public string Resets => "Resets " + FormatReset(ResetsAt, ResetFormat);

        /// <summary>History of the current window; only set in the pace layout.</summary>
        public PaceView? Pace { get; init; }

        /// <summary>Gets the warning triangle: little left, or projected to run out before the reset.</summary>
        public bool Warn => Low || Pace?.Pace.Verdict == PaceVerdict.RunsOut;
    }

    /// <param name="history">Recorded usage for the pace layout; without it that layout shows plain bars.</param>
    /// <param name="costLine">Cost text for the header, or null to leave it out.</param>
    /// <param name="color">Series color of bars, rings and charts (see <see cref="SystemAccent"/>).</param>
    /// <param name="showPrevious">Whether the pace charts show the previous window for comparison.</param>
    public static string Build(UsageResult result, string layout, UsageHistory? history = null, string? costLine = null,
        string color = UsageGraphics.Fill, bool showPrevious = true)
    {
        var body = new JsonArray();
        var snapshot = result.Snapshot;
        if (snapshot == null)
        {
            // Rows draws the message on the base surface under a separator, the other layouts in a tile
            body.Add(layout is UsageSettings.LayoutRows or UsageSettings.LayoutPace
                ? Container(ErrorBlock(result), separator: true, spacing: "medium")
                : Tile([ErrorBlock(result)]));
        }
        else
        {
            body.Add(Header(result, snapshot, costLine));
            var limits = Limits(snapshot);
            if (layout == UsageSettings.LayoutPace && history != null)
            {
                var now = DateTime.UtcNow;
                // Without a reset time no window is running, and the last recorded one is not what the value belongs to
                limits = limits.Select(l => l.ResetsAt == null
                    ? l
                    : l with { Pace = WithoutPrevious(history.GetView(l.Key, now), !showPrevious) }).ToList();
            }
            var blocks = layout switch
            {
                UsageSettings.LayoutPace => Pace(limits, color),
                UsageSettings.LayoutTiles => Tiles(limits, color),
                UsageSettings.LayoutRings => Rings(limits, color),
                UsageSettings.LayoutFocus => Focus(limits, color),
                _ => Rows(limits, color),
            };
            foreach (var block in blocks)
            {
                body.Add(block);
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

    private static List<Limit> Limits(UsageSnapshot snapshot)
    {
        var limits = new List<Limit>
        {
            new(UsageHistory.SessionKey, "Session (5h)", Percent(snapshot.SessionLeftPercent), snapshot.SessionResetsAt, "HH:mm"),
            new(UsageHistory.WeekKey, "Week (all models)", Percent(snapshot.WeeklyLeftPercent), snapshot.WeeklyResetsAt, "ddd HH:mm"),
        };
        // The designs cover up to four limits: the two general ones and up to two per-model ones
        limits.AddRange(snapshot.ModelLimits.Take(2).Select(l => new Limit(
            UsageHistory.ModelKey(l.ModelDisplayName!), $"Week — {l.ModelDisplayName}", Math.Clamp(l.PercentLeft, 0, 100), l.ResetsAt, "ddd HH:mm")));
        return limits;
    }

    private static int Percent(double value) => Math.Clamp((int)Math.Round(value), 0, 100);

    private static string FormatReset(DateTime? resetsAtUtc, string format) =>
        resetsAtUtc?.ToLocalTime().ToString(format, CultureInfo.InvariantCulture) ?? "—";

    // First line: plan on the left, "Last updated" (or the stale reason in warning color) on the right,
    // the cost line between them. The stale reason needs the room, so the cost line gives way to it.
    private static JsonObject Header(UsageResult result, UsageSnapshot snapshot, string? costLine)
    {
        var plan = Col("auto", Text(snapshot.Plan ?? "", "small", subtle: true));
        if (result.IsStale)
        {
            return ColumnSet(null, plan, Col("stretch",
                Text($"Showing data from {snapshot.FetchedAt.ToLocalTime():HH:mm} — {DescribeFailure(result)}",
                    "small", color: "warning", align: "right", wrap: true)));
        }

        var updated = Text($"Last updated {snapshot.FetchedAt.ToLocalTime():HH:mm}", "small", subtle: true, align: "right");
        return costLine == null
            ? ColumnSet(null, plan, Col("stretch", updated))
            : ColumnSet(null, plan, Col("stretch", Text(costLine, "small", subtle: true, align: "center")), Col("auto", updated));
    }

    // ── Pace: one line per limit, its texts on the left and the burn-down chart of its window beside them ──

    private static IEnumerable<JsonNode> Pace(List<Limit> limits, string color)
    {
        // All texts share one column, so the chart gets the rest of the narrow flyout. The heights use
        // up what the flyout can grow to; four limits only fit with a lower chart and a smaller value.
        // Two keep the height of three: taller charts look squat at this width.
        var compact = limits.Count > 3;
        var chartHeight = compact ? 76 : 104;
        const int chartWidth = ContentWidth - LabelWidth - MediumGap;
        return limits.Select(limit =>
        {
            var chart = limit.Pace != null
                ? Image(UsageGraphics.Pace(chartWidth, chartHeight, limit.Pace, limit.Warn, color), chartWidth, chartHeight)
                // Nothing recorded yet (or no reset time): the plain bar still shows the level
                : BarImage(chartWidth, 8, limit.PercentLeft, limit.Low, color);
            // Keeps the charts on the right edge where the page is wider than the flyout
            chart["horizontalAlignment"] = "right";
            var texts = new List<JsonNode>
            {
                Label(limit, bold: true),
                Value(limit.PercentLeft, compact ? "large" : "extraLarge", spacing: "none"),
            };
            var verdict = limit.Pace != null ? DescribePace(limit.Pace.Pace) : "";
            if (verdict.Length > 0)
            {
                texts.Add(Text(verdict, "small", subtle: true, spacing: "none"));
            }
            texts.Add(Text(limit.Resets, "small", subtle: true, spacing: "none"));
            return (JsonNode)Container(
                ColumnSet(null,
                    VCenter(Col($"{LabelWidth}px", texts.ToArray())),
                    VCenter(Col("stretch", chart), "medium")),
                separator: true, spacing: "medium");
        });
    }

    private static PaceView? WithoutPrevious(PaceView? view, bool drop) =>
        drop && view != null ? view with { Previous = null, PreviousStart = null } : view;

    /// <summary>The verdict in words, e.g. "On track" or "Runs out Mon 21:00"; empty when there is none.</summary>
    internal static string DescribePace(PaceResult pace) => pace.Verdict switch
    {
        PaceVerdict.OnTrack => "On track",
        PaceVerdict.Tight => "Tight",
        PaceVerdict.Idle => "Idle",
        PaceVerdict.RunsOut => "Runs out " + FormatRunsOut(pace.RunsOutAt),
        _ => "",
    };

    /// <summary>Time of day, with the weekday unless it is today; "early" when the time is not known.</summary>
    internal static string FormatRunsOut(DateTime? runsOutAtUtc)
    {
        if (runsOutAtUtc == null)
        {
            return "early";
        }
        var local = runsOutAtUtc.Value.ToLocalTime();
        return local.ToString(local.Date == DateTime.Now.Date ? "HH:mm" : "ddd HH:mm", CultureInfo.InvariantCulture);
    }

    // ── B · rows: one line per limit on the base surface, separator above each ──

    private static IEnumerable<JsonNode> Rows(List<Limit> limits, string color)
    {
        const int valueWidth = 104;
        const int barWidth = ContentWidth - LabelWidth - valueWidth - 2 * MediumGap;
        return limits.Select(limit => (JsonNode)Container(
            ColumnSet(null,
                Col($"{LabelWidth}px",
                    Label(limit, bold: true),
                    Text(limit.Resets, "small", subtle: true, spacing: "small")),
                VCenter(Col("stretch", BarImage(barWidth, 8, limit.PercentLeft, limit.Low, color)), "medium"),
                VCenter(Col($"{valueWidth}px", Value(limit.PercentLeft, "extraLarge", align: "right")), "medium")),
            separator: true, spacing: "medium"));
    }

    // Tiles and rings: up to three side by side, four as 2 × 2
    private static int PerRow(int count) => count == 4 ? 2 : count;

    // Width inside a tile when that many share the row
    private static int TileWidth(int perRow) => (ContentWidth - DefaultGap * (perRow - 1)) / perRow - 2 * TilePadding;

    private static IEnumerable<JsonNode> Grid(List<Limit> limits, Func<Limit, JsonObject> tile) =>
        limits.Chunk(PerRow(limits.Count)).Select((row, index) => (JsonNode)ColumnSet(index == 0 ? "medium" : "default",
            row.Select(limit => Col("stretch", tile(limit))).ToArray()));

    // ── A · tiles: one equally wide tile per limit (4 → 2 × 2) ──

    private static IEnumerable<JsonNode> Tiles(List<Limit> limits, string color)
    {
        var perRow = PerRow(limits.Count);
        var barWidth = TileWidth(perRow);
        return Grid(limits, limit => Tile(
        [
            // Three to a row leave no room for the longest label and the warning triangle at full size
            Label(limit, subtle: true, small: perRow > 2),
            Value(limit.PercentLeft, "extraLarge", spacing: "small"),
            BarImage(barWidth, 6, limit.PercentLeft, limit.Low, color, spacing: "default"),
            Text(limit.Resets, "small", subtle: true, spacing: "default"),
        ]));
    }

    // ── C · rings: tiles in a grid, ring on the left; three to a row have it above the texts ──

    private static IEnumerable<JsonNode> Rings(List<Limit> limits, string color)
    {
        var stacked = PerRow(limits.Count) > 2;
        return Grid(limits, limit =>
        {
            var ring = Image(UsageGraphics.Ring(72, 8, limit.PercentLeft, limit.Low, color), 72, 72);
            JsonNode[] texts =
            [
                Value(limit.PercentLeft, "extraLarge", spacing: stacked ? "default" : null),
                Label(limit, spacing: "small", small: true),
                Text(limit.Resets, "small", subtle: true, spacing: "small"),
            ];
            return Tile(stacked
                ? [ring, .. texts]
                : [ColumnSet(null, Col("auto", ring), VCenter(Col("stretch", texts), "default"))]);
        });
    }

    // ── D · focus: the tightest limit large at the top, the others compact below it ──

    private static IEnumerable<JsonNode> Focus(List<Limit> limits, string color)
    {
        var main = limits.MinBy(l => l.PercentLeft)!;
        var mainTile = Tile(
        [
            ColumnSet(null,
                Col("auto", Image(UsageGraphics.Ring(112, 12, main.PercentLeft, main.Low, color), 112, 112)),
                VCenter(Col("stretch",
                    Value(main.PercentLeft, "extraLarge"),
                    Label(main, bold: true, spacing: "small"),
                    Text(main.Resets, "small", subtle: true, spacing: "small")), "large")),
        ]);
        mainTile["spacing"] = "medium";

        // The others keep their original order
        const int valueWidth = 76;
        const int barWidth = ContentWidth - 2 * TilePadding - LabelWidth - valueWidth - 2 * MediumGap;
        var compact = limits.Where(l => !ReferenceEquals(l, main)).Select(limit => SetSpacing(Tile(
        [
            ColumnSet(null,
                VCenter(Col($"{LabelWidth}px",
                    Label(limit),
                    Text(limit.Resets, "small", subtle: true, spacing: "small"))),
                VCenter(Col("stretch", BarImage(barWidth, 6, limit.PercentLeft, limit.Low, color)), "medium"),
                VCenter(Col($"{valueWidth}px", Value(limit.PercentLeft, "medium", align: "right")), "medium")),
        ]), "default"));

        return [mainTile, .. compact];
    }

    // ── Error without data: symbol, title and hint ──

    private static JsonObject ErrorBlock(UsageResult result)
    {
        var (title, hint) = DescribeError(result);
        var texts = new List<JsonNode> { Text(title, "medium", bold: true, wrap: true) };
        if (hint.Length > 0)
        {
            texts.Add(Text(hint, "default", subtle: true, wrap: true, spacing: "small"));
        }
        return ColumnSet(null,
            Col("auto", Image(UsageGraphics.ErrorIcon, 32, 32)),
            SetSpacing(Col("stretch", texts.ToArray()), "large"));
    }

    internal static (string Title, string Hint) DescribeError(UsageResult result)
    {
        var retry = result.RetryAt != null ? $"Next attempt at {result.RetryAt.Value.ToLocalTime():HH:mm}." : "";
        return result.Reason switch
        {
            UsageFailureReason.NoCredentials => ("No credentials found", "Sign in to Claude Code to start tracking usage."),
            UsageFailureReason.TokenExpired => ("Login token expired", "Open Claude Code (CLI or VS Code extension) once to refresh it — the value will update automatically."),
            UsageFailureReason.HttpError when result.HttpStatusCode == 429 => ("Rate limited by the API", retry),
            UsageFailureReason.HttpError => ($"API error {result.HttpStatusCode}", retry),
            UsageFailureReason.NetworkError => ("Network error", ("Please check your connection. " + retry).Trim()),
            UsageFailureReason.ParseError => ("Failed to parse usage data", retry),
            _ => ("Failed to fetch usage data", ""),
        };
    }

    /// <summary>One-line failure text, used for the stale hint and as a plain fallback.</summary>
    internal static string DescribeFailure(UsageResult result)
    {
        var (title, hint) = DescribeError(result);
        return hint.Length > 0 ? $"{title}. {hint}" : $"{title}.";
    }

    // ── Adaptive Card element helpers ──

    // Label of a limit; a running-low limit gets the warning triangle right after it
    private static JsonObject Label(Limit limit, bool bold = false, bool subtle = false, string? spacing = null, bool small = false)
    {
        var label = Text(limit.Label, small ? "small" : "default", bold: bold, subtle: subtle, spacing: spacing);
        if (!limit.Warn)
        {
            return label;
        }

        label.Remove("spacing");
        var set = ColumnSet(spacing,
            Col("auto", label),
            VCenter(Col("auto", Image(UsageGraphics.WarningIcon, 14, 14)), "small"));
        return set;
    }

    internal static JsonObject Tile(IEnumerable<JsonNode> items) => new()
    {
        ["type"] = "Container",
        ["style"] = "emphasis",
        ["items"] = new JsonArray(items.ToArray()),
    };

    internal static JsonObject Container(JsonNode item, bool separator, string spacing) => new()
    {
        ["type"] = "Container",
        ["separator"] = separator,
        ["spacing"] = spacing,
        ["items"] = new JsonArray(item),
    };

    internal static JsonObject Col(string width, params JsonNode[] items) => new()
    {
        ["type"] = "Column",
        ["width"] = width,
        ["items"] = new JsonArray(items),
    };

    internal static JsonObject VCenter(JsonObject column, string? spacing = null)
    {
        column["verticalContentAlignment"] = "center";
        return spacing != null ? SetSpacing(column, spacing) : column;
    }

    internal static JsonObject SetSpacing(JsonObject element, string spacing)
    {
        element["spacing"] = spacing;
        return element;
    }

    internal static JsonObject ColumnSet(string? spacing, params JsonObject[] columns)
    {
        var set = new JsonObject
        {
            ["type"] = "ColumnSet",
            ["columns"] = new JsonArray(columns),
        };
        if (spacing != null)
        {
            set["spacing"] = spacing;
        }
        return set;
    }

    internal static JsonObject Text(string text, string size, bool bold = false, bool subtle = false,
        string? color = null, string? align = null, bool wrap = false, string? spacing = null)
    {
        var block = new JsonObject
        {
            ["type"] = "TextBlock",
            ["text"] = text,
            ["wrap"] = wrap,
        };
        if (size != "default")
        {
            block["size"] = size;
        }
        if (bold)
        {
            block["weight"] = "bolder";
        }
        if (subtle)
        {
            block["isSubtle"] = true;
        }
        if (color != null)
        {
            block["color"] = color;
        }
        if (align != null)
        {
            block["horizontalAlignment"] = align;
        }
        if (spacing != null)
        {
            block["spacing"] = spacing;
        }
        return block;
    }

    internal static JsonObject Image(string url, int width, int height, string? spacing = null)
    {
        var image = new JsonObject
        {
            ["type"] = "Image",
            ["url"] = url,
            ["width"] = $"{width}px",
            ["height"] = $"{height}px",
        };
        if (spacing != null)
        {
            image["spacing"] = spacing;
        }
        return image;
    }

    /// <summary>
    /// Bar that fills its column: drawn at the width it has in the flyout, but asking for more than any
    /// column offers. The host cuts that down to the column and stretches the drawing into it.
    /// </summary>
    internal static JsonObject BarImage(int width, int height, int percentLeft, bool low, string color, string? spacing = null) =>
        Image(UsageGraphics.Bar(width, height, percentLeft, low, color), 2000, height, spacing);

    /// <summary>Percent and "left" as two text runs on one baseline.</summary>
    private static JsonObject Value(int percentLeft, string size, string? align = null, string? spacing = null)
    {
        var block = new JsonObject
        {
            ["type"] = "RichTextBlock",
            ["inlines"] = new JsonArray(
                new JsonObject { ["type"] = "TextRun", ["text"] = $"{percentLeft}%", ["size"] = size, ["weight"] = "bolder" },
                new JsonObject { ["type"] = "TextRun", ["text"] = " left", ["size"] = "small", ["isSubtle"] = true }),
        };
        if (align != null)
        {
            block["horizontalAlignment"] = align;
        }
        if (spacing != null)
        {
            block["spacing"] = spacing;
        }
        return block;
    }
}
