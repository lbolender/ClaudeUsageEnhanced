using System.Globalization;
using System.Text;
using ClaudeUsage.History;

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

    /// <summary>
    /// Burn-down chart of one limit's window: time runs left to right from the window start to the
    /// reset, the share left runs from 100 % at the top to 0 % at the bottom. It shows the even pace
    /// as a diagonal, the previous window faintly, the recorded course with its gaps dotted, and the
    /// projection dashed. A projection that hits zero before the reset is drawn in the warning color.
    /// </summary>
    public static string Pace(int width, int height, PaceView view)
    {
        const double padX = 5, padY = 5;
        var plotWidth = width - 2 * padX;
        var plotHeight = height - 2 * padY;
        var span = (view.ResetsAt - view.WindowStart).TotalSeconds;

        double X(DateTime time) => padX + Math.Clamp((time - view.WindowStart).TotalSeconds / span, 0, 1) * plotWidth;
        double Y(double used) => padY + Math.Clamp(used, 0, 100) / 100 * plotHeight;
        string P(double x, double y) => F(x) + " " + F(y);

        var sb = new StringBuilder();
        sb.Append(Inv($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width}\" height=\"{height}\" viewBox=\"0 0 {width} {height}\" fill=\"none\" stroke-linecap=\"round\" stroke-linejoin=\"round\">"));

        // Zero line and the even pace that would use the limit up exactly at the reset
        var left = F(padX);
        var right = F(padX + plotWidth);
        var top = F(Y(0));
        var bottom = F(Y(100));
        sb.Append(Inv($"<path d=\"M{left} {bottom}H{right}\" stroke=\"{Track}\" stroke-opacity=\"{TrackOpacity}\" stroke-width=\"1\"/>"));
        sb.Append(Inv($"<path d=\"M{left} {top}L{right} {bottom}\" stroke=\"{Track}\" stroke-opacity=\"{TrackOpacity}\" stroke-width=\"1\"/>"));

        // Previous window, placed by its own start
        if (view.Previous is { Count: > 0 } previous && view.PreviousStart is { } previousStart)
        {
            var path = new StringBuilder("M" + P(padX, Y(0)));
            foreach (var sample in Thin(previous.Select(s => (padX + Math.Clamp((s.Time - previousStart).TotalSeconds / span, 0, 1) * plotWidth, Y(s.Used)))))
            {
                path.Append("L" + P(sample.X, sample.Y));
            }
            sb.Append(Inv($"<path d=\"{path}\" stroke=\"{Track}\" stroke-opacity=\"0.4\" stroke-width=\"1\" stroke-dasharray=\"1 3\"/>"));
        }

        if (view.Samples.Count > 0)
        {
            // The window start is a known point: nothing was used yet
            var times = new List<DateTime> { view.WindowStart };
            var points = new List<(double X, double Y)> { (padX, Y(0)) };
            foreach (var sample in view.Samples)
            {
                if (sample.Time > times[^1])
                {
                    times.Add(sample.Time);
                    points.Add((X(sample.Time), Y(sample.Used)));
                }
            }

            var area = new StringBuilder("M" + P(points[0].X, Y(100)));
            var solid = new StringBuilder();
            var gaps = new StringBuilder();
            var penDown = false;
            var lastDrawn = points[0];
            area.Append("L" + P(points[0].X, points[0].Y));
            for (var i = 1; i < points.Count; i++)
            {
                var isLast = i == points.Count - 1;
                var isGap = times[i] - times[i - 1] > UsageHistory.GapThreshold;
                // Several samples on one pixel column add nothing; gaps and the last point always count
                if (!isLast && !isGap && points[i].X - lastDrawn.X < 0.75)
                {
                    continue;
                }

                area.Append("L" + P(points[i].X, points[i].Y));
                if (isGap)
                {
                    gaps.Append("M" + P(lastDrawn.X, lastDrawn.Y) + "L" + P(points[i].X, points[i].Y));
                    penDown = false;
                }
                else
                {
                    solid.Append((penDown ? "" : "M" + P(lastDrawn.X, lastDrawn.Y)) + "L" + P(points[i].X, points[i].Y));
                    penDown = true;
                }
                lastDrawn = points[i];
            }
            area.Append("L" + P(lastDrawn.X, Y(100)) + "Z");

            var runsOut = view.Pace.Verdict == PaceVerdict.RunsOut;
            var accent = runsOut ? Warn : Fill;
            sb.Append(Inv($"<path d=\"{area}\" fill=\"{Fill}\" fill-opacity=\"0.16\"/>"));
            if (gaps.Length > 0)
            {
                sb.Append(Inv($"<path d=\"{gaps}\" stroke=\"{Fill}\" stroke-opacity=\"0.7\" stroke-width=\"1.5\" stroke-dasharray=\"0.5 3.5\"/>"));
            }
            if (solid.Length > 0)
            {
                sb.Append(Inv($"<path d=\"{solid}\" stroke=\"{Fill}\" stroke-width=\"2\"/>"));
            }

            // Projection from the latest reading on
            var now = points[^1];
            (double X, double Y)? end = view.Pace.Verdict switch
            {
                PaceVerdict.RunsOut when view.Pace.RunsOutAt is { } at => (X(at), Y(100)),
                PaceVerdict.OnTrack or PaceVerdict.Tight => (padX + plotWidth, Y(view.Pace.ProjectedUsed)),
                PaceVerdict.Idle => (padX + plotWidth, now.Y),
                _ => null,
            };
            if (end is { } target && target.X > now.X + 1)
            {
                sb.Append(Inv($"<path d=\"M{P(now.X, now.Y)}L{P(target.X, target.Y)}\" stroke=\"{accent}\" stroke-opacity=\"{(runsOut ? "1" : "0.75")}\" stroke-width=\"1.5\" stroke-dasharray=\"3 3.5\"/>"));
                if (runsOut)
                {
                    // Where the limit runs dry
                    sb.Append(Inv($"<path d=\"M{F(target.X)} {F(target.Y - 5)}V{F(target.Y)}\" stroke=\"{Warn}\" stroke-width=\"2\"/>"));
                }
            }
            sb.Append(Inv($"<circle cx=\"{F(now.X)}\" cy=\"{F(now.Y)}\" r=\"3.5\" fill=\"{accent}\"/>"));
        }

        sb.Append("</svg>");
        return DataUri(sb.ToString());
    }

    // Drops points that fall on the same pixel column as the one before
    private static IEnumerable<(double X, double Y)> Thin(IEnumerable<(double X, double Y)> points)
    {
        double? lastX = null;
        foreach (var point in points)
        {
            if (lastX == null || point.X - lastX >= 0.75)
            {
                lastX = point.X;
                yield return point;
            }
        }
    }

    /// <summary>
    /// One column per value (e.g. per day of the month). Columns up to <paramref name="current"/> are
    /// drawn by their value, the current one stronger; later ones are only a stub on the baseline.
    /// </summary>
    public static string Columns(int width, int height, IReadOnlyList<double> values, int current)
    {
        const double gap = 3;
        var count = Math.Max(1, values.Count);
        var columnWidth = (width - gap * (count - 1)) / count;
        var max = values.Count > 0 ? values.Max() : 0;
        var radius = F(Math.Min(2, columnWidth / 2));

        var sb = new StringBuilder();
        sb.Append(Inv($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width}\" height=\"{height}\" viewBox=\"0 0 {width} {height}\" preserveAspectRatio=\"none\">"));
        for (var i = 0; i < values.Count; i++)
        {
            var x = F(i * (columnWidth + gap));
            var hasValue = i <= current && values[i] > 0 && max > 0;
            if (hasValue)
            {
                // Never lower than 3 px, so a cheap day still shows
                var columnHeight = Math.Max(3, values[i] / max * height);
                sb.Append(Inv($"<rect x=\"{x}\" y=\"{F(height - columnHeight)}\" width=\"{F(columnWidth)}\" height=\"{F(columnHeight)}\" rx=\"{radius}\" fill=\"{Fill}\" fill-opacity=\"{(i == current ? "1" : "0.55")}\"/>"));
            }
            else
            {
                sb.Append(Inv($"<rect x=\"{x}\" y=\"{F(height - 2)}\" width=\"{F(columnWidth)}\" height=\"2\" rx=\"1\" fill=\"{Track}\" fill-opacity=\"{TrackOpacity}\"/>"));
            }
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
