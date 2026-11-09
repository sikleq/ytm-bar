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
}
