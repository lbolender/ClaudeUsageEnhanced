using System.Globalization;
using System.Text;
using ClaudeUsage.History;

namespace ClaudeUsage.Pages;

/// <summary>
/// Bars, rings and symbols of the flyout as SVG data URIs. Adaptive Cards can only color text
/// from the host theme, so everything with its own color or shape is an image. The series color
/// is passed in (the Windows accent in the shade for the current theme, see <see cref="SystemAccent"/>);
/// track, warning and symbol colors work on both the light and the dark theme as they are.
/// </summary>
internal static class UsageGraphics
{
    /// <summary>Neutral series color, used when the accent color is not known.</summary>
    internal const string Fill = "#8A8A8A";
    private const string Track = "#808080";
    private const string TrackOpacity = "0.28";
    private const string Warn = "#D97757";

    /// <summary>Horizontal progress bar; <paramref name="percentLeft"/> is the filled share.</summary>
    public static string Bar(int width, int height, int percentLeft, bool low, string color = Fill)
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
            sb.Append(Inv($"<rect width=\"{fillWidth}\" height=\"{height}\" rx=\"{radius}\" fill=\"{(low ? Warn : color)}\"/>"));
        }
        sb.Append("</svg>");
        return DataUri(sb.ToString());
    }

    /// <summary>Progress ring starting at 12 o'clock, clockwise.</summary>
    public static string Ring(int diameter, int stroke, int percentLeft, bool low, string color = Fill)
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
            sb.Append(Inv($"<circle cx=\"{center}\" cy=\"{center}\" r=\"{F(radius)}\" stroke=\"{(low ? Warn : color)}\" stroke-linecap=\"round\" stroke-dasharray=\"{dash}\" transform=\"rotate(-90 {center} {center})\"/>"));
        }
        sb.Append("</svg>");
        return DataUri(sb.ToString());
    }

    /// <summary>
    /// Burn-down chart of one limit's window: time runs left to right from the window start to the
    /// reset, the share left runs from 100 % at the top to 0 % at the bottom. Everything sits on a
    /// faint rounded track: the even pace as a hairline diagonal, the previous window as a faint line,
    /// the recorded course as a line over a fading area, the projection dashed and the latest reading
    /// as a dot with a soft halo.
    /// <paramref name="color"/> is the series color; with <paramref name="warn"/> (little left) or a
    /// projection that hits zero before the reset, the series is drawn in the warning color.
    /// Only SVG that Direct2D renders: shapes, paths, linear gradients, clip paths, opacity, dashes.
    /// </summary>
    public static string Pace(int width, int height, PaceView view, bool warn = false, string color = Fill)
    {
        // The course runs from 100 % to 0 % a little inside the track, so a full or an exhausted limit
        // is not glued to its edge; padding and inset together keep the halo inside the image
        const double padX = 6, padY = 4, inset = 2, radius = 4, halo = 6;
        var left = padX;
        var right = width - padX;
        var top = padY;
        var bottom = height - padY;
        var span = (view.ResetsAt - view.WindowStart).TotalSeconds;

        double X(DateTime time) => left + Math.Clamp((time - view.WindowStart).TotalSeconds / span, 0, 1) * (right - left);
        double Y(double used) => top + inset + Math.Clamp(used, 0, 100) / 100 * (bottom - top - 2 * inset);
        string P(double x, double y) => F(x) + " " + F(y);

        var runsOut = view.Pace.Verdict == PaceVerdict.RunsOut;
        var series = warn || runsOut ? Warn : color;
        const string Clip = " clip-path=\"url(#c)\"";

        var sb = new StringBuilder();
        sb.Append(Inv($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width}\" height=\"{height}\" viewBox=\"0 0 {width} {height}\" fill=\"none\" stroke-linecap=\"round\" stroke-linejoin=\"round\">"));
        sb.Append("<defs>");
        sb.Append(Inv($"<clipPath id=\"c\"><rect x=\"{F(left)}\" y=\"{F(top)}\" width=\"{F(right - left)}\" height=\"{F(bottom - top)}\" rx=\"{F(radius)}\"/></clipPath>"));
        // One ramp from the top to the bottom of the track, so every row fades the same way
        sb.Append(Inv($"<linearGradient id=\"a\" gradientUnits=\"userSpaceOnUse\" x1=\"0\" y1=\"{F(top)}\" x2=\"0\" y2=\"{F(bottom)}\">"));
        sb.Append(Inv($"<stop offset=\"0\" stop-color=\"{series}\" stop-opacity=\"0.32\"/><stop offset=\"1\" stop-color=\"{series}\" stop-opacity=\"0.04\"/></linearGradient>"));
        sb.Append("</defs>");

        // Track, and the even pace that would use the limit up exactly at the reset
        sb.Append(Inv($"<rect x=\"{F(left)}\" y=\"{F(top)}\" width=\"{F(right - left)}\" height=\"{F(bottom - top)}\" rx=\"{F(radius)}\" fill=\"{Track}\" fill-opacity=\"0.1\"/>"));
        sb.Append(Inv($"<path d=\"M{P(left, Y(0))}L{P(right, Y(100))}\" stroke=\"{Track}\" stroke-opacity=\"0.45\" stroke-width=\"1\"{Clip}/>"));

        // Previous window, placed by its own start; never in the warning color, it is history
        if (view.Previous is { Count: > 0 } previous && view.PreviousStart is { } previousStart)
        {
            var path = new StringBuilder("M" + P(left, Y(0)));
            foreach (var sample in Thin(previous.Select(s => (left + Math.Clamp((s.Time - previousStart).TotalSeconds / span, 0, 1) * (right - left), Y(s.Used)))))
            {
                path.Append("L" + P(sample.X, sample.Y));
            }
            sb.Append(Inv($"<path d=\"{path}\" stroke=\"{color}\" stroke-opacity=\"0.35\" stroke-width=\"1.25\"{Clip}/>"));
        }

        if (view.Samples.Count > 0)
        {
            // The window start is a known point: nothing was used yet
            var lastTime = view.WindowStart;
            var points = new List<(double X, double Y)> { (left, Y(0)) };
            foreach (var sample in view.Samples)
            {
                if (sample.Time > lastTime)
                {
                    lastTime = sample.Time;
                    points.Add((X(sample.Time), Y(sample.Used)));
                }
            }

            // Stretches without readings (PC off) are bridged by a straight line: usage only grows,
            // so the course lies close to it, and a different style there would make the line patchy
            var line = new StringBuilder("M" + P(points[0].X, points[0].Y));
            var lastDrawn = points[0];
            for (var i = 1; i < points.Count; i++)
            {
                // Several samples on one pixel column add nothing; the last point always counts
                if (i < points.Count - 1 && points[i].X - lastDrawn.X < 0.75)
                {
                    continue;
                }
                line.Append("L" + P(points[i].X, points[i].Y));
                lastDrawn = points[i];
            }
            var area = $"M{P(points[0].X, bottom)}L{line.ToString()[1..]}L{P(lastDrawn.X, bottom)}Z";

            sb.Append(Inv($"<path d=\"{area}\" fill=\"url(#a)\"{Clip}/>"));
            sb.Append(Inv($"<path d=\"{line}\" stroke=\"{series}\" stroke-width=\"2\"/>"));

            // Projection from the latest reading on
            var now = points[^1];
            (double X, double Y)? end = view.Pace.Verdict switch
            {
                PaceVerdict.RunsOut when view.Pace.RunsOutAt is { } at => (X(at), Y(100)),
                PaceVerdict.OnTrack or PaceVerdict.Tight => (right, Y(view.Pace.ProjectedUsed)),
                PaceVerdict.Idle => (right, now.Y),
                _ => null,
            };
            if (end is { } target && target.X > now.X + 1)
            {
                sb.Append(Inv($"<path d=\"M{P(now.X, now.Y)}L{P(target.X, target.Y)}\" stroke=\"{series}\" stroke-opacity=\"{(runsOut ? "1" : "0.7")}\" stroke-width=\"1.5\" stroke-dasharray=\"3 3.5\"/>"));
                if (runsOut)
                {
                    // Where the limit runs dry: an open ring, so it reads on any surface
                    sb.Append(Inv($"<circle cx=\"{F(target.X)}\" cy=\"{F(target.Y)}\" r=\"3\" stroke=\"{Warn}\" stroke-width=\"1.5\"/>"));
                }
            }

            // Latest reading with a halo in its own color: a ring in the surface color would need the theme
            sb.Append(Inv($"<circle cx=\"{F(now.X)}\" cy=\"{F(now.Y)}\" r=\"{F(halo)}\" fill=\"{series}\" fill-opacity=\"0.22\"/>"));
            sb.Append(Inv($"<circle cx=\"{F(now.X)}\" cy=\"{F(now.Y)}\" r=\"4\" fill=\"{series}\"/>"));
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
    public static string Columns(int width, int height, IReadOnlyList<double> values, int current, string color = Fill)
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
                sb.Append(Inv($"<rect x=\"{x}\" y=\"{F(height - columnHeight)}\" width=\"{F(columnWidth)}\" height=\"{F(columnHeight)}\" rx=\"{radius}\" fill=\"{color}\" fill-opacity=\"{(i == current ? "1" : "0.55")}\"/>"));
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
