using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ClaudeUsage.History;

/// <summary>What the flyout needs to draw one limit's pace chart and verdict.</summary>
public sealed record PaceView(
    DateTime WindowStart,
    DateTime ResetsAt,
    IReadOnlyList<UsageSample> Samples,
    DateTime? PreviousStart,
    IReadOnlyList<UsageSample>? Previous,
    PaceResult Pace);

/// <summary>
/// Records how each limit's usage develops inside its current window and keeps it on disk, so the
/// curve survives a restart. A window is identified by its reset time; the window before the
/// current one is kept for comparison.
/// </summary>
public sealed class UsageHistory
{
    public const string SessionKey = "session";
    public const string WeekKey = "week";

    public static string ModelKey(string displayName) => "model:" + displayName;

    // A reset time moving by less than this is jitter, not a new window
    private static readonly TimeSpan ResetTolerance = TimeSpan.FromMinutes(5);
    // An unchanged value is only written again after this long
    private static readonly TimeSpan UnchangedInterval = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ForgetAfter = TimeSpan.FromDays(14);
    private const int WindowsKept = 3;

    private sealed class Window(DateTime resetsAt)
    {
        public DateTime ResetsAt = resetsAt;
        public readonly List<UsageSample> Samples = [];
        // Newest reading; not in Samples while it only repeats the last written value
        public UsageSample? Latest;
    }

    private readonly Lock _lock = new();
    private readonly Dictionary<string, List<Window>> _windows = [];
    private readonly Dictionary<string, VerdictSmoother> _smoothers = [];
    private readonly string? _filePath;
    private readonly Action<string> _log;

    /// <param name="filePath">History file; null keeps the history in memory only.</param>
    public UsageHistory(string? filePath, Action<string>? log = null)
    {
        _filePath = filePath;
        _log = log ?? (_ => { });
        Load();
    }

    public static TimeSpan WindowLength(string key) => key == SessionKey ? TimeSpan.FromHours(5) : TimeSpan.FromDays(7);

    /// <summary>
    /// Whether one of the limits was reset after the reading of <paramref name="fetchedAt"/>, which makes
    /// it outdated however young it is. The API gets a few seconds to switch to the new window.
    /// </summary>
    public static bool ResetSince(DateTime fetchedAt, DateTime now, params IEnumerable<DateTime?> resets) =>
        resets.Any(reset => reset + ResetGrace is { } due && fetchedAt < due && due <= now);

    private static readonly TimeSpan ResetGrace = TimeSpan.FromSeconds(10);

    private static TimeSpan Lookback(string key) => key == SessionKey ? TimeSpan.FromMinutes(45) : TimeSpan.FromHours(24);

    /// <summary>Adds a reading. Readings without a reset time cannot be placed in a window and are skipped.</summary>
    public void Record(string key, DateTime time, double used, DateTime? resetsAt)
    {
        if (resetsAt == null)
        {
            return;
        }

        lock (_lock)
        {
            var lines = Apply(key, time, used, resetsAt.Value, thin: true);
            if (lines == null)
            {
                return;
            }

            if (!_smoothers.TryGetValue(key, out var smoother))
            {
                _smoothers[key] = smoother = new VerdictSmoother();
            }
            if (lines.NewWindow)
            {
                smoother.Reset();
            }
            smoother.Push(RawPace(key, _windows[key][^1], time));

            if (_filePath != null && lines.Written.Count > 0)
            {
                try
                {
                    var window = _windows[key][^1];
                    File.AppendAllLines(_filePath, lines.Written.Select(s => FormatLine(key, window.ResetsAt, s)));
                }
                catch (Exception ex)
                {
                    _log($"History: append failed: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }
    }

    private sealed record Applied(bool NewWindow, List<UsageSample> Written);

    // Puts a reading into its window; returns null when it was ignored
    private Applied? Apply(string key, DateTime time, double used, DateTime resetsAt, bool thin)
    {
        if (!_windows.TryGetValue(key, out var windows))
        {
            _windows[key] = windows = [];
        }

        var newWindow = false;
        var window = windows.Count > 0 ? windows[^1] : null;
        if (window == null || (resetsAt - window.ResetsAt).Duration() > ResetTolerance)
        {
            window = new Window(resetsAt);
            windows.Add(window);
            if (windows.Count > WindowsKept)
            {
                windows.RemoveRange(0, windows.Count - WindowsKept);
            }
            newWindow = true;
        }
        else
        {
            window.ResetsAt = resetsAt;
        }

        var sample = new UsageSample(time, Math.Clamp(used, 0, 100));
        var newest = window.Latest ?? (window.Samples.Count > 0 ? window.Samples[^1] : (UsageSample?)null);
        if (newest != null && time <= newest.Value.Time)
        {
            return null;
        }

        var written = new List<UsageSample>();
        if (window.Samples.Count > 0 && thin)
        {
            var last = window.Samples[^1];
            var unchanged = Math.Abs(last.Used - sample.Used) < 0.005;
            if (unchanged && time - last.Time < UnchangedInterval)
            {
                window.Latest = sample;
                return new Applied(newWindow, written);
            }
            // Keep the end of a flat stretch, so the rise after it is not drawn as a slow slope
            if (!unchanged && window.Latest is { } held && held.Time > last.Time)
            {
                window.Samples.Add(held);
                written.Add(held);
            }
        }

        window.Samples.Add(sample);
        window.Latest = sample;
        written.Add(sample);
        return new Applied(newWindow, written);
    }

    /// <summary>
    /// Chart data and verdict of a limit's newest window; null when nothing is recorded. A window that
    /// has ended is still returned, but without a verdict: until the first reading of the next one
    /// arrives, its values are the ones on display.
    /// </summary>
    public PaceView? GetView(string key, DateTime now)
    {
        lock (_lock)
        {
            if (!_windows.TryGetValue(key, out var windows) || windows.Count == 0)
            {
                return null;
            }

            var window = windows[^1];
            // A held verdict keeps the time and projection it was shown with; the fresh result
            // belongs to another verdict (taking only its time left "runs out" without one)
            var pace = RawPace(key, window, now);
            if (now < window.ResetsAt && _smoothers.TryGetValue(key, out var smoother) && smoother.ShownResult is { } shown && shown.Verdict != pace.Verdict)
            {
                pace = shown;
            }

            var length = WindowLength(key);
            var previous = windows.Count > 1 ? windows[^2] : null;
            return new PaceView(
                window.ResetsAt - length,
                window.ResetsAt,
                Samples(window),
                previous != null ? previous.ResetsAt - length : null,
                previous != null ? Samples(previous) : null,
                pace);
        }
    }

    private static PaceResult RawPace(string key, Window window, DateTime now) => PaceCalculator.Compute(
        Samples(window), window.ResetsAt - WindowLength(key), window.ResetsAt, now, Lookback(key),
        requireAverage: key != SessionKey);

    private static List<UsageSample> Samples(Window window)
    {
        var samples = new List<UsageSample>(window.Samples);
        if (window.Latest is { } latest && (samples.Count == 0 || latest.Time > samples[^1].Time))
        {
            samples.Add(latest);
        }
        return samples;
    }

    // ── Persistence: one JSON object per line: {"k":key,"r":reset,"t":time,"u":used} ──

    private static string FormatLine(string key, DateTime resetsAt, UsageSample sample)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("k", key);
            writer.WriteString("r", resetsAt.ToString("O", CultureInfo.InvariantCulture));
            writer.WriteString("t", sample.Time.ToString("O", CultureInfo.InvariantCulture));
            writer.WriteNumber("u", Math.Round(sample.Used, 2));
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private void Load()
    {
        if (_filePath == null || !File.Exists(_filePath))
        {
            return;
        }

        try
        {
            var lineCount = 0;
            foreach (var line in File.ReadLines(_filePath))
            {
                lineCount++;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    var root = doc.RootElement;
                    var key = root.GetProperty("k").GetString()!;
                    var resetsAt = ParseTime(root.GetProperty("r").GetString());
                    var time = ParseTime(root.GetProperty("t").GetString());
                    Apply(key, time, root.GetProperty("u").GetDouble(), resetsAt, thin: false);
                }
                catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException)
                {
                    // A torn or foreign line is dropped by the rewrite below
                }
            }

            // Limits that no longer exist (e.g. a model limit the plan lost) are forgotten
            var cutoff = DateTime.UtcNow - ForgetAfter;
            foreach (var key in _windows.Where(p => p.Value.Count == 0 || p.Value[^1].ResetsAt < cutoff).Select(p => p.Key).ToList())
            {
                _windows.Remove(key);
            }

            var kept = _windows.SelectMany(p => p.Value.SelectMany(w => w.Samples.Select(s => FormatLine(p.Key, w.ResetsAt, s)))).ToList();
            if (kept.Count != lineCount)
            {
                var temp = _filePath + ".tmp";
                File.WriteAllLines(temp, kept);
                File.Move(temp, _filePath, overwrite: true);
            }
        }
        catch (Exception ex)
        {
            _log($"History: load failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static DateTime ParseTime(string? text) =>
        DateTime.Parse(text!, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime();
}
