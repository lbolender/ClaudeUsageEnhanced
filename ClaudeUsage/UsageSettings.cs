using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ClaudeUsage;

/// <summary>
/// User-facing options shown on the extension's settings page in Command Palette.
/// Changes apply without a restart: the flyout reads the layout on every open, the dock
/// band listens to <see cref="Changed"/> and swaps its icons right away.
/// </summary>
internal sealed class UsageSettings : JsonSettingsManager
{
    public const string LayoutRows = "rows";
    public const string LayoutTiles = "tiles";
    public const string LayoutRings = "rings";
    public const string LayoutFocus = "focus";

    private static readonly string[] Layouts = [LayoutRows, LayoutTiles, LayoutRings, LayoutFocus];

    private readonly ChoiceSetSetting _layout = new("flyoutLayout", "Flyout layout", "Layout of the usage flyout",
    [
        new("Rows", LayoutRows),
        new("Tiles", LayoutTiles),
        new("Rings", LayoutRings),
        new("Focus", LayoutFocus),
    ])
    { Value = LayoutRows };

    private readonly ChoiceSetSetting _dockIcons = new("dockIcons", "Dock icons", "Icons shown next to the dock values",
    [
        new("New", "new"),
        new("Classic", "classic"),
    ])
    { Value = "new" };

    /// <summary>Raised after the user saved changed settings.</summary>
    public event Action? Changed;

    // Unknown or missing values fall back to the default layout
    public string Layout => Layouts.Contains(_layout.Value) ? _layout.Value! : LayoutRows;

    public bool ClassicDockIcons => _dockIcons.Value == "classic";

    public UsageSettings()
    {
        FilePath = Path.Combine(Utilities.BaseSettingsPath("ClaudeUsage"), "settings.json");

        Settings.Add(_layout);
        Settings.Add(_dockIcons);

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
