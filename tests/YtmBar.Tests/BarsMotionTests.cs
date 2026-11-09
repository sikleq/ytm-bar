using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class BarsMotionTests
{
    private const double Frame = 1.0 / 60;

    private static BarsMotion Run(double[] targets, int frames, BarsMotion? motion = null)
    {
        motion ??= new BarsMotion();
        motion.Resize(targets.Length, 0);
        for (var f = 0; f < frames; f++)
            motion.Step(targets, Frame);
        return motion;
    }

    [Fact]
    public void Step_RisesToLoudTargetWithinFewFrames()
    {
        var motion = Run([1.0], 5);

        Assert.True(motion.Levels[0] > 0.99);
    }

    [Fact]
    public void Step_FallsFasterOverTime_LikeGravity()
    {
        var motion = Run([1.0], 10);
        var target = new[] { 0.0 };

        motion.Step(target, Frame);
        var firstDrop = 1 - motion.Levels[0];
        var before = motion.Levels[0];
        for (var f = 0; f < 5; f++)
            motion.Step(target, Frame);
        var laterDrop = before - motion.Levels[0];

        Assert.True(laterDrop / 5 > firstDrop * 2, $"падение должно ускоряться: {firstDrop} → {laterDrop / 5}");
    }

    [Fact]
    public void Step_FullHeightFallsWithinOneSecond()
    {
        var motion = Run([1.0], 10);

        Run([0.0], 60, motion);

        Assert.Equal(0, motion.Levels[0], 3);
    }

    [Fact]
    public void Peak_HoldsAfterBarDrops_ThenFallsToBar()
    {
        var motion = Run([1.0], 10);
        var silence = new[] { 0.0 };

        for (var f = 0; f < 25; f++) // ~0,42 с: меньше задержки пика
            motion.Step(silence, Frame);
        Assert.True(motion.Levels[0] < 0.6, $"полоса уже упала: {motion.Levels[0]}");
        Assert.Equal(1, motion.Peaks[0], 3);

        for (var f = 0; f < 120; f++)
            motion.Step(silence, Frame);
        Assert.Equal(motion.Levels[0], motion.Peaks[0], 3);
    }

    [Fact]
    public void Step_ReportsSettledOnlyWhenEverythingStopped()
    {
        var motion = Run([0.5], 1);

        Assert.False(motion.Step([0.5], Frame));
        Run([0.5], 200, motion);
        Assert.True(motion.Step([0.5], Frame));
    }

    [Fact]
    public void Step_SameMotionAtAnyFrameRate()
    {
        var at60 = Run([1.0], 10);
        var at30 = new BarsMotion();
        at30.Resize(1, 0);
        for (var f = 0; f < 5; f++)
            at30.Step([1.0], 2 * Frame);
        for (var f = 0; f < 15; f++)
        {
            at60.Step([0.0], Frame);
            at60.Step([0.0], Frame);
            at30.Step([0.0], 2 * Frame);
        }

        Assert.Equal(at60.Levels[0], at30.Levels[0], 1);
    }

    [Fact]
    public void Spread_RaisesNeighboursOfLoudBand_WithFalloff()
    {
        double[] levels = [0, 0, 1, 0, 0];

        BarsMotion.Spread(levels, falloff: 2);

        Assert.Equal([0.25, 0.5, 1, 0.5, 0.25], levels);
    }

    [Fact]
    public void Spread_KeepsBandsThatAreAlreadyLouder()
    {
        double[] levels = [0.9, 0.1, 1];

        BarsMotion.Spread(levels, falloff: 2);

        Assert.Equal([0.9, 0.5, 1], levels);
    }
}

public sealed class WaveformTests
{
    [Fact]
    public void Triggered_StartsAtRisingZeroCrossing()
    {
        // Синус начинается с середины спада: окно должно начаться там, где он снова идёт вверх через ноль.
        var samples = Enumerable.Range(0, 400).Select(i => (float)Math.Sin(2 * Math.PI * (i + 60) / 80)).ToArray();
        var points = new double[10];

        var peak = Waveform.Triggered(samples, 80, points);

        Assert.InRange(points[0], 0, 0.5);
        Assert.True(points[2] > 0.5, "через четверть периода — вершина");
        Assert.True(points[7] < -0.5, "через три четверти — низ");
        Assert.InRange(peak, 0.8, 1);
    }

    [Fact]
    public void Triggered_SilenceGivesZeroPeak()
    {
        var points = new double[8];

        var peak = Waveform.Triggered(new float[256], 128, points);

        Assert.Equal(0, peak);
        Assert.All(points, p => Assert.Equal(0, p));
    }

    [Fact]
    public void Triggered_WindowLongerThanSamples_DoesNotThrow()
    {
        var points = new double[16];

        Waveform.Triggered(new float[] { -1, 1, -1, 1 }, 1024, points);
    }
}

// Кадры визуализатора останавливаются на паузе (09.11.2026: после смены стиля с осциллографа таймер не засыпал).
public sealed class BarsSleepTests
{
    [Fact]
    public void Paused_OtherStyle_SleepsEvenIfScopeWasLive() =>
        Assert.True(YtmBar.Shell.BarsVisualizer.CanSleep(playing: false, settled: true, BarsMode.BarsBottom, scopeLive: true));

    [Fact]
    public void Paused_Scope_WaitsForTheLineToSettle() =>
        Assert.False(YtmBar.Shell.BarsVisualizer.CanSleep(playing: false, settled: true, BarsMode.Scope, scopeLive: true));

    [Fact]
    public void Playing_NeverSleeps() =>
        Assert.False(YtmBar.Shell.BarsVisualizer.CanSleep(playing: true, settled: true, BarsMode.BarsBottom, scopeLive: false));
}
