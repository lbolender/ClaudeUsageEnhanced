using System.Globalization;
using System.Text;

namespace ClaudeUsage.Pages;

/// <summary>
/// Bars, rings and symbols of the flyout as SVG data URIs. Adaptive Cards can only color text
/// from the host theme, so everything with its own color or shape is an image. The colors work
/// on both the light and the dark theme, which is why no theme detection is needed.
/// </summary>
internal static class UsageGraphics
{
    private const string Fill = "#8A8A8A";
    private const string Track = "#808080";
    private const string TrackOpacity = "0.28";
    private const string Warn = "#D97757";

    /// <summary>Horizontal progress bar; <paramref name="percentLeft"/> is the filled share.</summary>
    public static string Bar(int width, int height, int percentLeft, bool low)
    {
        var percent = Math.Clamp(percentLeft, 0, 100);
        var radius = F(height / 2.0);
        var sb = new StringBuilder();
        // preserveAspectRatio="none": the host may give the image a width other than the drawn one
        sb.Append(Inv($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width}\" height=\"{height}\" viewBox=\"0 0 {width} {height}\" preserveAspectRatio=\"none\">"));
        sb.Append(Inv($"<rect width=\"{width}\" height=\"{height}\" rx=\"{radius}\" fill=\"{Track}\" fill-opacity=\"{TrackOpacity}\"/>"));
        if (percent > 0)
        {
            // Never narrower than the bar is high, so a small value still shows as a round dot
            var fillWidth = F(Math.Max(height, width * percent / 100.0));
            sb.Append(Inv($"<rect width=\"{fillWidth}\" height=\"{height}\" rx=\"{radius}\" fill=\"{(low ? Warn : Fill)}\"/>"));
        }
        sb.Append("</svg>");
        return DataUri(sb.ToString());
    }

    /// <summary>Progress ring starting at 12 o'clock, clockwise.</summary>
    public static string Ring(int diameter, int stroke, int percentLeft, bool low)
    {
        var percent = Math.Clamp(percentLeft, 0, 100);
        var center = F(diameter / 2.0);
        var radius = (diameter - stroke) / 2.0;
        var circumference = 2 * Math.PI * radius;
        var sb = new StringBuilder();
        sb.Append(Inv($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{diameter}\" height=\"{diameter}\" viewBox=\"0 0 {diameter} {diameter}\" fill=\"none\" stroke-width=\"{stroke}\">"));
        sb.Append(Inv($"<circle cx=\"{center}\" cy=\"{center}\" r=\"{F(radius)}\" stroke=\"{Track}\" stroke-opacity=\"{TrackOpacity}\"/>"));
        if (percent > 0)
        {
            var dash = $"{F(circumference * percent / 100.0)} {F(circumference)}";
            sb.Append(Inv($"<circle cx=\"{center}\" cy=\"{center}\" r=\"{F(radius)}\" stroke=\"{(low ? Warn : Fill)}\" stroke-linecap=\"round\" stroke-dasharray=\"{dash}\" transform=\"rotate(-90 {center} {center})\"/>"));
        }
        sb.Append("</svg>");
        return DataUri(sb.ToString());
    }

    public static string WarningIcon { get; } = DataUri(
        "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"14\" height=\"14\" viewBox=\"0 0 16 16\">" +
        $"<path d=\"M8 1.5 15 14H1Z\" fill=\"{Warn}\"/>" +
        "<path d=\"M8 6v4\" fill=\"none\" stroke=\"#FFFFFF\" stroke-width=\"1.6\" stroke-linecap=\"round\"/>" +
        "<circle cx=\"8\" cy=\"12\" r=\"0.9\" fill=\"#FFFFFF\"/>" +
        "</svg>");

    public static string ErrorIcon { get; } = DataUri(
        "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"32\" height=\"32\" viewBox=\"0 0 32 32\" " +
        $"fill=\"none\" stroke=\"{Fill}\" stroke-width=\"2\" stroke-linecap=\"round\">" +
        "<circle cx=\"16\" cy=\"16\" r=\"12\"/><path d=\"M16 9.5v8\"/><path d=\"M16 22v.2\"/>" +
        "</svg>");

    private static string F(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Inv(FormattableString value) => FormattableString.Invariant(value);

    private static string DataUri(string svg) =>
        "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));
}
