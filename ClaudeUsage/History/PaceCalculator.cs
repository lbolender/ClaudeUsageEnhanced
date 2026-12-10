namespace ClaudeUsage.History;

/// <summary>One observation of a limit: how many percent were used at a point in time (UTC).</summary>
public readonly record struct UsageSample(DateTime Time, double Used);

public enum PaceVerdict
{
    /// <summary>Too little data, or no reset time, to say anything.</summary>
    Unknown,
    /// <summary>Nothing was used recently.</summary>
    Idle,
    OnTrack,
    /// <summary>
    /// Projected to end between 90 and 100 percent used; for long windows also when the recent rate
    /// alone overshoots.
    /// </summary>
    Tight,
    /// <summary>Projected to hit 100 percent before the reset.</summary>
    RunsOut,
}

/// <summary>
/// Projection for one limit. <paramref name="ProjectedUsed"/> is the expected percent used at the
/// reset (may exceed 100); <paramref name="RunsOutAt"/> is set when the limit is projected to run dry.
/// </summary>
public sealed record PaceResult(
    PaceVerdict Verdict,
    double RatePerHour,
    double SafeRatePerHour,
    double ProjectedUsed,
    DateTime? RunsOutAt)
{
    public static readonly PaceResult None = new(PaceVerdict.Unknown, 0, 0, 0, null);
}

/// <summary>
/// Pure burn-rate math: given the samples of the current window, projects the usage at the reset.
/// </summary>
public static class PaceCalculator
{
    /// <summary>Projected usage from this share on counts as tight.</summary>
    public const double TightThreshold = 90;

    // Percent per hour below which the recent consumption counts as none at all
    private const double IdleRate = 0.01;

    /// <param name="samples">Samples of the current window in time order, the last one being the latest reading.</param>
    /// <param name="windowStart">Start of the window; usage is known to be 0 there.</param>
    /// <param name="lookback">Span over which the recent rate is measured.</param>
    /// <param name="requireAverage">
    /// For long windows: only report <see cref="PaceVerdict.RunsOut"/> when the average since the
    /// window start overshoots as well, so a busy workday is not extrapolated over nights and weekends.
    /// </param>
    public static PaceResult Compute(IReadOnlyList<UsageSample> samples, DateTime windowStart, DateTime resetsAt,
        DateTime now, TimeSpan lookback, bool requireAverage)
    {
        if (samples.Count == 0)
        {
            return PaceResult.None;
        }

        var used = Math.Clamp(samples[^1].Used, 0, 100);
        var remainingHours = (resetsAt - now).TotalHours;
        var elapsedHours = (now - windowStart).TotalHours;
        if (remainingHours <= 0 || elapsedHours <= 0)
        {
            return PaceResult.None;
        }

        var safeRate = (100 - used) / remainingHours;
        if (used >= 100)
        {
            return new PaceResult(PaceVerdict.RunsOut, 0, 0, 100, samples[^1].Time);
        }

        // Too early in the window: a few percent in the first minutes would project absurd totals
        if (elapsedHours < lookback.TotalHours / 3)
        {
            return new PaceResult(PaceVerdict.Unknown, 0, safeRate, used, null);
        }

        var averageRate = used / elapsedHours;
        var lookbackStart = now - lookback;
        var recentRate = lookbackStart <= windowStart
            ? averageRate
            : Math.Max(0, used - UsedAt(samples, windowStart, lookbackStart)) / lookback.TotalHours;

        if (recentRate < IdleRate)
        {
            return new PaceResult(PaceVerdict.Idle, 0, safeRate, used, null);
        }

        var projectedRecent = used + recentRate * remainingHours;
        var rate = requireAverage ? Math.Min(recentRate, averageRate) : recentRate;
        var projected = used + rate * remainingHours;

        PaceVerdict verdict;
        if (projected > 100)
        {
            verdict = PaceVerdict.RunsOut;
        }
        // A busy day warns even while the average holds it back. An average that overshoots only because
        // of an earlier burst does not: usage has slowed since, and the dashed projection follows the slower rate
        else if (projected >= TightThreshold || (requireAverage && projectedRecent > 100))
        {
            verdict = PaceVerdict.Tight;
        }
        else
        {
            verdict = PaceVerdict.OnTrack;
        }

        DateTime? runsOutAt = verdict == PaceVerdict.RunsOut && rate > 0
            ? now.AddHours((100 - used) / rate)
            : null;
        return new PaceResult(verdict, rate, safeRate, projected, runsOutAt);
    }

    /// <summary>
    /// Percent used at <paramref name="time"/>, linearly interpolated between the surrounding
    /// samples; the window start counts as a sample with 0 percent.
    /// </summary>
    public static double UsedAt(IReadOnlyList<UsageSample> samples, DateTime windowStart, DateTime time)
    {
        var previous = new UsageSample(windowStart, 0);
        foreach (var sample in samples)
        {
            if (sample.Time >= time)
            {
                var span = (sample.Time - previous.Time).TotalSeconds;
                if (span <= 0)
                {
                    return sample.Used;
                }
                var share = Math.Clamp((time - previous.Time).TotalSeconds / span, 0, 1);
                return previous.Used + (sample.Used - previous.Used) * share;
            }
            if (sample.Time > previous.Time)
            {
                previous = sample;
            }
        }
        return previous.Used;
    }
}

/// <summary>
/// Keeps a shown verdict steady: a different verdict only replaces it once two readings in a row
/// agree on it, so the dock icon and the text do not flicker around a threshold.
/// </summary>
public sealed class VerdictSmoother
{
    private PaceVerdict? _shown;
    private PaceVerdict? _pending;

    public PaceVerdict Shown => _shown ?? PaceVerdict.Unknown;

    /// <summary>
    /// Result of the latest reading that agreed with the shown verdict. While a verdict is held
    /// against a newer reading, its time and projection come from here: the newer reading's own
    /// result belongs to a different verdict (a "runs out" has no time without it).
    /// </summary>
    public PaceResult? ShownResult { get; private set; }

    /// <summary>Feeds the result of a new reading and returns the verdict to show.</summary>
    public PaceVerdict Push(PaceResult raw)
    {
        var shown = Push(raw.Verdict);
        if (raw.Verdict == shown)
        {
            ShownResult = raw;
        }
        return shown;
    }

    /// <summary>Feeds the verdict of a new reading and returns the verdict to show.</summary>
    public PaceVerdict Push(PaceVerdict raw)
    {
        if (_shown == null || raw == _shown)
        {
            _shown = raw;
            _pending = null;
        }
        else if (raw == _pending)
        {
            _shown = raw;
            _pending = null;
        }
        else
        {
            _pending = raw;
        }
        return _shown.Value;
    }

    public void Reset()
    {
        _shown = null;
        _pending = null;
        ShownResult = null;
    }
}
