using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class SparksTests
{
    private const double Frame = 1.0 / 60;

    private static int CountAfter(double level, int frames)
    {
        var sparks = new Sparks(new Random(1));
        var levels = Enumerable.Repeat(level, 10).ToArray();
        for (var f = 0; f < frames; f++)
            sparks.Step(levels, Frame);
        return sparks.Items.Count;
    }

    [Fact]
    public void Silence_GivesNoSparks() => Assert.Equal(0, CountAfter(0.05, 120));

    [Fact]
    public void LouderBands_GiveMoreSparks() => Assert.True(CountAfter(0.9, 30) > CountAfter(0.35, 30) * 2);

    [Fact]
    public void Count_NeverExceedsCap() => Assert.True(CountAfter(1, 600) <= Sparks.MaxCount);

    [Fact]
    public void SuddenJump_ThrowsBurst()
    {
        var sparks = new Sparks(new Random(3));
        sparks.Step(new double[10], Frame);

        sparks.Step(Enumerable.Repeat(1.0, 10).ToArray(), Frame);

        Assert.True(sparks.Items.Count >= 15, $"после подскока всех полос искр мало: {sparks.Items.Count}");
    }

    [Fact]
    public void Sparks_RiseFadeAndDie()
    {
        var sparks = new Sparks(new Random(5));
        sparks.Step(new double[4], Frame);
        sparks.Step(Enumerable.Repeat(1.0, 4).ToArray(), Frame);
        var first = sparks.Items[0];
        var quiet = new double[4];

        sparks.Step(quiet, 0.1);
        var later = sparks.Items[0];
        Assert.True(later.Y > first.Y);
        Assert.True(later.Glow < first.Glow);

        for (var f = 0; f < 120; f++)
            sparks.Step(quiet, Frame);
        Assert.Empty(sparks.Items);
    }
}
