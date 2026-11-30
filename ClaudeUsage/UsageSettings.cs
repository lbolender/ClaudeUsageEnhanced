using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ClaudeUsage;

/// <summary>
/// User-facing options shown on the extension's settings page in Command Palette.
/// Changes apply without a restart: the flyout reads the layout on every open, the dock
/// band listens to <see cref="Changed"/> and swaps its icons right away.
/// </summary>
internal sealed class UsageSettings : JsonSettingsManager
{
    public const string LayoutPace = "pace";
    public const string LayoutRows = "rows";
    public const string LayoutTiles = "tiles";
    public const string LayoutRings = "rings";
    public const string LayoutFocus = "focus";

    private static readonly string[] Layouts = [LayoutPace, LayoutRows, LayoutTiles, LayoutRings, LayoutFocus];

    private readonly ChoiceSetSetting _layout = new("flyoutLayout", "Flyout layout", "Layout of the usage flyout",
    [
        new("Pace", LayoutPace),
        new("Rows", LayoutRows),
        new("Tiles", LayoutTiles),
        new("Rings", LayoutRings),
        new("Focus", LayoutFocus),
    ])
    { Value = LayoutPace };

    private readonly ToggleSetting _dockCost = new("dockCost", "Cost in dock",
        "Show what today's usage would have cost at API prices as a dock item", true);

    private readonly ToggleSetting _chartPrevious = new("chartPrevious", "Previous window in charts",
        "Show the previous window as a faint comparison line in the pace charts", true);

    private readonly ChoiceSetSetting _dockIcons = new("dockIcons", "Dock icons", "Icons shown next to the dock values",
    [
        new("New", "new"),
        new("Classic", "classic"),
    ])
    { Value = "new" };

    /// <summary>Raised after the user saved changed settings.</summary>
    public event Action? Changed;

    // Unknown or missing values fall back to the default layout
    public string Layout => Layouts.Contains(_layout.Value) ? _layout.Value! : LayoutPace;

    public bool ClassicDockIcons => _dockIcons.Value == "classic";

    public bool DockCost => _dockCost.Value;

    public bool ChartPrevious => _chartPrevious.Value;

    public UsageSettings()
    {
        FilePath = Path.Combine(Utilities.BaseSettingsPath("ClaudeUsage"), "settings.json");

        Settings.Add(_layout);
        Settings.Add(_chartPrevious);
        Settings.Add(_dockIcons);
        Settings.Add(_dockCost);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            LoadSettings();
        }
        catch (Exception ex)
        {
            // A broken or unreadable file must not keep the extension from starting; defaults apply
            DebugLog.WriteLine($"Settings: load failed: {ex.GetType().Name}: {ex.Message}");
        }

        Settings.SettingsChanged += (_, _) =>
        {
            try
            {
                SaveSettings();
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"Settings: save failed: {ex.GetType().Name}: {ex.Message}");
            }

            try
            {
                Changed?.Invoke();
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"Settings: change handler failed: {ex}");
            }
        };
    }
}
