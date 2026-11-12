using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class TimeTextTests
{
    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(7, "0:07")]
    [InlineData(225, "3:45")]
    [InlineData(3723, "1:02:03")]
    [InlineData(-5, "0:00")]
    public void Format_LooksLikeTheSite(int seconds, string expected) =>
        Assert.Equal(expected, TimeText.Format(seconds));

    [Theory]
    [InlineData(0, 200, 180, 0)]
    [InlineData(100, 200, 180, 90)]
    [InlineData(200, 200, 180, 180)]
    [InlineData(-10, 200, 180, 0)]
    [InlineData(250, 200, 180, 180)]
    [InlineData(100, 200, 0, 0)]
    public void SecondAt_MapsWidgetProgressLineToSong(double x, double width, int duration, int expected) =>
        Assert.Equal(expected, SeekPosition.SecondAt(x, width, duration));

    // Линия прогресса едет по кадру на пиксель: трёхминутная песня в виджете — 2–3 кадра в секунду, а не 15 (12.11.2026).
    [Theory]
    [InlineData(1.0 / 180, 400, 3)]
    [InlineData(1.0 / 600, 400, 1)]
    [InlineData(0.04, 800, 15)]
    [InlineData(0, 400, 1)]
    [InlineData(double.NaN, 400, 1)]
    public void GlideFrames_OneFramePerPixel(double fraction, double width, int expected) =>
        Assert.Equal(expected, SeekPosition.GlideFrames(fraction, width));
}
