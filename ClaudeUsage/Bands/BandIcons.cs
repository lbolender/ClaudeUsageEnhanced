using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ClaudeUsage.Bands;

internal static class BandIcons
{
    // One kind per dock item and state. Each kind exists in two sets: "new" (line icons from the
    // design handoff, default) and "classic" (Claude logo, calendar glyph, feather).
    // CmdPal does not resolve fill="currentColor" in SVGs to the theme foreground, so every
    // themed icon has an explicit light/dark pair; the "low" variants are brand-colored.
    public const string Session = "session";
    public const string SessionLow = "session-low";
    public const string Week = "week";
    public const string WeekLow = "week-low";
    public const string Model = "model";
    public const string ModelLow = "model-low";

    private static IconInfo Create(string kind, bool classic) => classic ? CreateClassic(kind) : CreateNew(kind);

    private static IconInfo CreateNew(string kind) => kind switch
    {
        Session => Themed("session"),
        SessionLow => Single("session-low"),
        Week => Themed("week"),
        WeekLow => Single("week-low"),
        Model => Themed("model"),
        ModelLow => Single("model-low"),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static IconInfo CreateClassic(string kind) => kind switch
    {
        Session => Themed("claude-outline"),
        // The brand-colored logo is the classic "running low" warning for both general limits
        SessionLow or WeekLow => Single("claude-filled"),
        // Segoe Fluent calendar glyph; glyphs follow the theme automatically
        Week => new IconInfo(""),
        Model => Themed("fable-feather"),
        ModelLow => Single("fable-feather-low"),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    // First path is used on the light theme (dark strokes), second on the dark theme (white strokes)
    private static IconInfo Themed(string name) => IconHelpers.FromRelativePaths(
        $"Assets\\icons\\{name}-light.svg",
        $"Assets\\icons\\{name}-dark.svg");

    private static IconInfo Single(string name) => IconHelpers.FromRelativePath($"Assets\\icons\\{name}.svg");

    // Only reassign the icon when it actually changes, so the dock does not redraw it every refresh
    public static void Apply(ListItem item, ref string? appliedKey, string kind, bool classic)
    {
        var key = (classic ? "classic:" : "new:") + kind;
        if (key == appliedKey)
        {
            return;
        }
        try
        {
            item.Icon = Create(kind, classic);
            appliedKey = key;
        }
        catch { /* fallback: leave existing icon */ }
    }
}
