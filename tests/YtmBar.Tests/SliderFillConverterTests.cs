using System.Globalization;
using YtmBar.Shell;

namespace YtmBar.Tests;

public sealed class SliderFillConverterTests
{
    private static double Fill(double value, double min, double max, double width) =>
        (double)new SliderFillConverter().Convert([value, min, max, width], typeof(double), "12", CultureInfo.InvariantCulture);

    [Theory]
    [InlineData(0, 6)]       // пусто: до центра ручки у левого края
    [InlineData(50, 106)]    // середина: 6 + 0,5 × (212 − 12)
    [InlineData(100, 206)]   // полно: до центра ручки у правого края
    [InlineData(150, 206)]   // значение за пределами не вылезает
    public void Convert_ReachesThumbCenter(double value, double expected) =>
        Assert.Equal(expected, Fill(value, 0, 100, 212), 3);

    [Fact]
    public void Convert_ReturnsZero_BeforeLayout() =>
        Assert.Equal(0.0, Fill(50, 0, 100, 0));
}
