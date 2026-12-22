using ClaudeUsage.History;

namespace ClaudeUsage.Tests;

public class PaceCalculatorTests
{
    private static readonly DateTime Start = new(2026, 11, 28, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Reset = Start.AddHours(5);
    private static readonly TimeSpan Lookback = TimeSpan.FromMinutes(45);

    private static UsageSample At(double minutes, double used) => new(Start.AddMinutes(minutes), used);

    private static PaceResult Session(DateTime now, params UsageSample[] samples) =>
        PaceCalculator.Compute(samples, Start, Reset, now, Lookback, requireAverage: false);

    [Fact]
    public void No_samples_is_unknown()
    {
        Assert.Equal(PaceVerdict.Unknown, Session(Start.AddHours(1)).Verdict);
    }

    [Fact]
    public void Too_early_in_the_window_is_unknown()
    {
        var pace = Session(Start.AddMinutes(5), At(5, 4));
        Assert.Equal(PaceVerdict.Unknown, pace.Verdict);
    }

    [Fact]
    public void Slow_steady_use_is_on_track()
    {
        // 10 % per hour → 50 % at the reset
        var pace = Session(Start.AddHours(2), At(60, 10), At(120, 20));
        Assert.Equal(PaceVerdict.OnTrack, pace.Verdict);
        Assert.Equal(50, pace.ProjectedUsed, 1);
        Assert.Null(pace.RunsOutAt);
    }

    [Fact]
    public void Projection_between_90_and_100_is_tight()
    {
        // 19 % per hour → 95 % at the reset
        var pace = Session(Start.AddHours(2), At(60, 19), At(120, 38));
        Assert.Equal(PaceVerdict.Tight, pace.Verdict);
    }

    [Fact]
    public void Fast_use_runs_out_at_the_projected_time()
    {
        // 30 % per hour: 60 % after 2 h, the remaining 40 % last another 80 minutes
        var now = Start.AddHours(2);
        var pace = Session(now, At(60, 30), At(120, 60));
        Assert.Equal(PaceVerdict.RunsOut, pace.Verdict);
        Assert.Equal(now.AddMinutes(80), pace.RunsOutAt!.Value, TimeSpan.FromSeconds(1));
        Assert.Equal(40.0 / 3, pace.SafeRatePerHour, 2);
    }

    [Fact]
    public void Recent_rate_decides_not_the_average()
    {
        // 50 % in the first hour, nothing in the last 45 minutes
        var pace = Session(Start.AddHours(2), At(60, 50), At(75, 50), At(120, 50));
        Assert.Equal(PaceVerdict.Idle, pace.Verdict);
    }

    [Fact]
    public void An_empty_limit_has_run_out()
    {
        var pace = Session(Start.AddHours(3), At(60, 50), At(170, 100));
        Assert.Equal(PaceVerdict.RunsOut, pace.Verdict);
    }

    [Fact]
    public void A_gap_is_bridged_by_interpolation()
    {
        // No samples for 3 hours; the lookback starts inside the gap
        var used = PaceCalculator.UsedAt([At(30, 10), At(210, 40)], Start, Start.AddMinutes(120));
        Assert.Equal(25, used, 3);
    }

    [Fact]
    public void Usage_before_the_first_sample_starts_at_zero()
    {
        Assert.Equal(5, PaceCalculator.UsedAt([At(60, 10)], Start, Start.AddMinutes(30)), 3);
    }

    [Fact]
    public void Week_needs_both_rates_to_overshoot()
    {
        var start = new DateTime(2026, 11, 23, 0, 0, 0, DateTimeKind.Utc);
        var reset = start.AddDays(7);
        var now = start.AddDays(4);
        var lookback = TimeSpan.FromHours(24);
        // Quiet for three days (9 %), then a busy day (+20 %)
        UsageSample[] busyDay = [new(start.AddDays(3), 9), new(now, 29)];
        var pace = PaceCalculator.Compute(busyDay, start, reset, now, lookback, requireAverage: true);
        // recent: 29 + 20 × 3 = 89; average: 29 + 7.25 × 3 = 50.75
        Assert.Equal(PaceVerdict.OnTrack, pace.Verdict);

        // Much busier day: recent alone overshoots, the average does not → tight, not "runs out"
        UsageSample[] veryBusyDay = [new(start.AddDays(3), 9), new(now, 39)];
        pace = PaceCalculator.Compute(veryBusyDay, start, reset, now, lookback, requireAverage: true);
        Assert.Equal(PaceVerdict.Tight, pace.Verdict);
        Assert.Null(pace.RunsOutAt);

        // Busy all week: both overshoot
        UsageSample[] busyWeek = [new(start.AddDays(3), 45), new(now, 64)];
        pace = PaceCalculator.Compute(busyWeek, start, reset, now, lookback, requireAverage: true);
        Assert.Equal(PaceVerdict.RunsOut, pace.Verdict);
        Assert.NotNull(pace.RunsOutAt);
    }

    [Fact]
    public void Week_with_a_heavy_start_and_a_quiet_day_is_on_track()
    {
        var start = new DateTime(2026, 11, 23, 0, 0, 0, DateTimeKind.Utc);
        var reset = start.AddDays(7);
        var now = start.AddDays(2);
        var lookback = TimeSpan.FromHours(24);
        // 26 % on the first evening, then only 3 % in the last day
        UsageSample[] heavyStart = [new(start.AddHours(10), 26), new(start.AddDays(1), 26), new(now, 29)];
        var pace = PaceCalculator.Compute(heavyStart, start, reset, now, lookback, requireAverage: true);
        // recent: 29 + 0.125 × 120 = 44; average: 29 + 29 / 48 × 120 = 101.5, overshooting on its own
        Assert.Equal(PaceVerdict.OnTrack, pace.Verdict);
        Assert.Equal(44, pace.ProjectedUsed, 1);
    }
}

public class VerdictSmootherTests
{
    [Fact]
    public void First_verdict_shows_immediately()
    {
        var smoother = new VerdictSmoother();
        Assert.Equal(PaceVerdict.OnTrack, smoother.Push(PaceVerdict.OnTrack));
    }

    [Fact]
    public void A_single_outlier_does_not_change_the_verdict()
    {
        var smoother = new VerdictSmoother();
        smoother.Push(PaceVerdict.OnTrack);
        Assert.Equal(PaceVerdict.OnTrack, smoother.Push(PaceVerdict.RunsOut));
        Assert.Equal(PaceVerdict.OnTrack, smoother.Push(PaceVerdict.OnTrack));
        Assert.Equal(PaceVerdict.OnTrack, smoother.Push(PaceVerdict.RunsOut));
    }

    [Fact]
    public void Two_readings_in_a_row_change_the_verdict()
    {
        var smoother = new VerdictSmoother();
        smoother.Push(PaceVerdict.OnTrack);
        smoother.Push(PaceVerdict.RunsOut);
        Assert.Equal(PaceVerdict.RunsOut, smoother.Push(PaceVerdict.RunsOut));
    }
}

public class UsageHistoryTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("claudeusage-tests-").FullName;
    private static readonly DateTime Reset = new(2026, 11, 28, 15, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Start = Reset.AddHours(-5);

    private string FilePath => Path.Combine(_dir, "history.jsonl");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Readings_without_a_reset_time_are_skipped()
    {
        var history = new UsageHistory(null);
        history.Record(UsageHistory.SessionKey, Start.AddMinutes(10), 5, null);
        Assert.Null(history.GetView(UsageHistory.SessionKey, Start.AddMinutes(11)));
    }

    [Fact]
    public void A_jittering_reset_time_stays_one_window()
    {
        var history = new UsageHistory(null);
        history.Record(UsageHistory.SessionKey, Start.AddMinutes(60), 10, Reset);
        history.Record(UsageHistory.SessionKey, Start.AddMinutes(64), 12, Reset.AddSeconds(40));
        history.Record(UsageHistory.SessionKey, Start.AddMinutes(68), 14, Reset.AddSeconds(-20));

        var view = history.GetView(UsageHistory.SessionKey, Start.AddMinutes(69))!;
        Assert.Equal(3, view.Samples.Count);
        Assert.Null(view.Previous);
    }

    [Fact]
    public void A_later_reset_time_starts_a_new_window_and_keeps_the_previous_one()
    {
        var history = new UsageHistory(null);
        history.Record(UsageHistory.SessionKey, Start.AddMinutes(60), 10, Reset);
        history.Record(UsageHistory.SessionKey, Start.AddMinutes(120), 30, Reset);
        var nextReset = Reset.AddHours(6);
        history.Record(UsageHistory.SessionKey, Reset.AddHours(1).AddMinutes(10), 2, nextReset);

        var view = history.GetView(UsageHistory.SessionKey, Reset.AddHours(1).AddMinutes(11))!;
        Assert.Equal(nextReset, view.ResetsAt);
        Assert.Single(view.Samples);
        Assert.Equal(2, view.Previous!.Count);
        Assert.Equal(Start, view.PreviousStart);
    }

    [Fact]
    public void An_expired_window_keeps_its_chart_without_a_verdict_until_the_next_reading()
    {
        var history = new UsageHistory(null);
        history.Record(UsageHistory.SessionKey, Start.AddMinutes(60), 50, Reset);
        Assert.Equal(PaceVerdict.RunsOut, history.GetView(UsageHistory.SessionKey, Start.AddMinutes(61))!.Pace.Verdict);

        var view = history.GetView(UsageHistory.SessionKey, Reset.AddMinutes(1))!;
        Assert.Equal(Reset, view.ResetsAt);
        Assert.Single(view.Samples);
        Assert.Equal(PaceVerdict.Unknown, view.Pace.Verdict);

        history.Record(UsageHistory.SessionKey, Reset.AddMinutes(2), 0, Reset.AddHours(5));
        Assert.Equal(Reset.AddHours(5), history.GetView(UsageHistory.SessionKey, Reset.AddMinutes(2))!.ResetsAt);
    }

    [Fact]
    public void A_reading_is_outdated_once_a_limit_was_reset_after_it()
    {
        var fetched = Reset.AddMinutes(-1);
        Assert.False(UsageHistory.ResetSince(fetched, Reset.AddSeconds(5), Reset, null));
        Assert.True(UsageHistory.ResetSince(fetched, Reset.AddSeconds(10), null, Reset));
        // Asked only once, even when the API still reports the old reset time
        Assert.False(UsageHistory.ResetSince(Reset.AddSeconds(10), Reset.AddSeconds(40), Reset));
    }

    [Fact]
    public void Unchanged_readings_are_thinned_but_the_latest_one_is_shown()
    {
        var history = new UsageHistory(FilePath);
        for (var minute = 60; minute <= 72; minute += 3)
        {
            history.Record(UsageHistory.SessionKey, Start.AddMinutes(minute), 10, Reset);
        }

        // Written: minute 60 and minute 72 (more than 10 minutes later)
        Assert.Equal(2, File.ReadAllLines(FilePath).Length);
        var view = history.GetView(UsageHistory.SessionKey, Start.AddMinutes(73))!;
        Assert.Equal(Start.AddMinutes(72), view.Samples[^1].Time);

        history.Record(UsageHistory.SessionKey, Start.AddMinutes(75), 10, Reset);
        view = history.GetView(UsageHistory.SessionKey, Start.AddMinutes(76))!;
        Assert.Equal(Start.AddMinutes(75), view.Samples[^1].Time);
        Assert.Equal(2, File.ReadAllLines(FilePath).Length);
    }

    [Fact]
    public void The_end_of_a_flat_stretch_is_kept_before_a_rise()
    {
        var history = new UsageHistory(FilePath);
        history.Record(UsageHistory.SessionKey, Start.AddMinutes(60), 10, Reset);
        history.Record(UsageHistory.SessionKey, Start.AddMinutes(63), 10, Reset);
        history.Record(UsageHistory.SessionKey, Start.AddMinutes(66), 10, Reset);
        history.Record(UsageHistory.SessionKey, Start.AddMinutes(69), 15, Reset);

        var view = history.GetView(UsageHistory.SessionKey, Start.AddMinutes(70))!;
        Assert.Equal([60, 66, 69], view.Samples.Select(s => (s.Time - Start).TotalMinutes));
        Assert.Equal(3, File.ReadAllLines(FilePath).Length);
    }

    [Fact]
    public void History_survives_a_restart()
    {
        var first = new UsageHistory(FilePath);
        first.Record(UsageHistory.SessionKey, Start.AddMinutes(60), 10, Reset);
        first.Record(UsageHistory.SessionKey, Start.AddMinutes(90), 25, Reset);
        first.Record(UsageHistory.WeekKey, Start.AddMinutes(90), 40, Reset.AddDays(3));

        var second = new UsageHistory(FilePath);
        var view = second.GetView(UsageHistory.SessionKey, Start.AddMinutes(91))!;
        Assert.Equal(2, view.Samples.Count);
        Assert.Equal(25, view.Samples[^1].Used);
        Assert.NotNull(second.GetView(UsageHistory.WeekKey, Start.AddMinutes(91)));
    }

    [Fact]
    public void A_broken_line_is_dropped_on_load()
    {
        var first = new UsageHistory(FilePath);
        first.Record(UsageHistory.SessionKey, Start.AddMinutes(60), 10, Reset);
        File.AppendAllText(FilePath, "{\"k\":\"session\",\"r\":\"2026-11-2");

        var second = new UsageHistory(FilePath);
        Assert.Single(second.GetView(UsageHistory.SessionKey, Start.AddMinutes(61))!.Samples);
        Assert.Single(File.ReadAllLines(FilePath));
    }

    [Fact]
    public void The_shown_verdict_needs_two_readings_to_change()
    {
        var history = new UsageHistory(null);
        // Steady 10 %/h, then a jump
        history.Record(UsageHistory.SessionKey, Start.AddMinutes(60), 10, Reset);
        history.Record(UsageHistory.SessionKey, Start.AddMinutes(120), 20, Reset);
        Assert.Equal(PaceVerdict.OnTrack, history.GetView(UsageHistory.SessionKey, Start.AddMinutes(120))!.Pace.Verdict);

        history.Record(UsageHistory.SessionKey, Start.AddMinutes(123), 60, Reset);
        Assert.Equal(PaceVerdict.OnTrack, history.GetView(UsageHistory.SessionKey, Start.AddMinutes(123))!.Pace.Verdict);

        history.Record(UsageHistory.SessionKey, Start.AddMinutes(126), 62, Reset);
        var pace = history.GetView(UsageHistory.SessionKey, Start.AddMinutes(126))!.Pace;
        Assert.Equal(PaceVerdict.RunsOut, pace.Verdict);
        Assert.NotNull(pace.RunsOutAt);
    }

    [Fact]
    public void A_held_runs_out_verdict_keeps_its_time()
    {
        var history = new UsageHistory(null);
        history.Record(UsageHistory.SessionKey, Start.AddMinutes(60), 10, Reset);
        history.Record(UsageHistory.SessionKey, Start.AddMinutes(120), 20, Reset);
        history.Record(UsageHistory.SessionKey, Start.AddMinutes(123), 60, Reset);
        history.Record(UsageHistory.SessionKey, Start.AddMinutes(126), 62, Reset);
        var runsOutAt = history.GetView(UsageHistory.SessionKey, Start.AddMinutes(126))!.Pace.RunsOutAt;

        // Usage stopped: the new reading alone says idle, the shown verdict stays "runs out" for now
        history.Record(UsageHistory.SessionKey, Start.AddMinutes(180), 62, Reset);
        var pace = history.GetView(UsageHistory.SessionKey, Start.AddMinutes(181))!.Pace;
        Assert.Equal(PaceVerdict.RunsOut, pace.Verdict);
        Assert.Equal(runsOutAt, pace.RunsOutAt);
    }
}
