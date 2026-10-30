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
}
