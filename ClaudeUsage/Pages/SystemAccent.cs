using Windows.UI;
using Windows.UI.ViewManagement;

namespace ClaudeUsage.Pages;

/// <summary>
/// Series color of the graphics: the Windows accent color in the shade Fluent uses for accent
/// fills, AccentLight2 on the dark theme and AccentDark1 on the light one. The host does not tell
/// extensions its theme, so the Windows app theme stands in for it; Command Palette follows it
/// unless its own theme setting is changed. Read on every card build, so a new theme or accent
/// shows the next time the flyout is drawn.
/// </summary>
internal static class SystemAccent
{
    private static readonly Lazy<UISettings?> Settings = new(() =>
    {
        try
        {
            return new UISettings();
        }
        catch (Exception ex)
        {
            DebugLog.WriteLine($"SystemAccent: UISettings unavailable ({ex.GetType().Name}: {ex.Message}), using the neutral color");
            return null;
        }
    });

    private static bool _failureLogged;

    /// <summary>The accent as "#RRGGBB", or the neutral color when Windows does not tell.</summary>
    public static string Current()
    {
        if (Settings.Value is not { } settings)
        {
            return UsageGraphics.Fill;
        }

        try
        {
            var accent = settings.GetColorValue(IsDark(settings) ? UIColorType.AccentLight2 : UIColorType.AccentDark1);
            return $"#{accent.R:X2}{accent.G:X2}{accent.B:X2}";
        }
        catch (Exception ex)
        {
            if (!_failureLogged)
            {
                _failureLogged = true;
                DebugLog.WriteLine($"SystemAccent: reading the accent failed ({ex.GetType().Name}: {ex.Message}), using the neutral color");
            }
            return UsageGraphics.Fill;
        }
    }

    // The app foreground is white on the dark theme and black on the light one (the check Microsoft documents)
    private static bool IsDark(UISettings settings)
    {
        Color foreground = settings.GetColorValue(UIColorType.Foreground);
        return 5 * foreground.G + 2 * foreground.R + foreground.B > 8 * 128;
    }
}
