using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class SmoothScrollTests
{
    [Fact]
    public void Step_MovesQuarterOfTheWay()
    {
        var (offset, target, done) = SmoothScroll.Step(0, 100, 200);

        Assert.Equal(25, offset);
        Assert.Equal(100, target);
        Assert.False(done);
    }

    [Fact]
    public void Step_Finishes_WhenContentGotShorterThanTarget()
    {
        // Список жанров стал короче: прежняя цель 300 недостижима, а подписка на каждый кадр не должна остаться навсегда.
        var (offset, target, done) = SmoothScroll.Step(50, 300, 50);

        Assert.Equal(50, offset);
        Assert.Equal(50, target);
        Assert.True(done);
    }

    [Fact]
    public void Step_Finishes_WhenNothingToScroll() =>
        Assert.True(SmoothScroll.Step(0, 120, -1).Done);

    [Fact]
    public void Step_AlwaysReachesTarget()
    {
        var (offset, target, done) = (0.0, 200.0, false);
        var frames = 0;
        while (!done && frames < 100)
        {
            (offset, target, done) = SmoothScroll.Step(offset, target, 200);
            frames++;
        }

        Assert.True(done);
        Assert.Equal(200, offset);
    }
}
