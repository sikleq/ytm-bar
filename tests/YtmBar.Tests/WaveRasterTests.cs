using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class WaveRasterTests
{
    private static int Alpha(int pixel) => (pixel >> 24) & 0xFF;

    [Fact]
    public void Stroke_CoversLineFully_AndLeavesFarPixelsEmpty()
    {
        var raster = new WaveRaster();
        raster.Resize(20, 10);
        var columns = Enumerable.Repeat(0xFF0000, 20).ToArray();

        raster.Stroke([2, 18], [5, 5], 2, columns, 1);

        Assert.Equal(unchecked((int)0xFFFF0000), raster.Pixels[4 * 20 + 10]);
        Assert.Equal(unchecked((int)0xFFFF0000), raster.Pixels[5 * 20 + 10]);
        Assert.Equal(0, raster.Pixels[0]);
        Assert.Equal(0, raster.Pixels[9 * 20 + 10]);
    }

    [Fact]
    public void Stroke_EdgeIsSoft()
    {
        var raster = new WaveRaster();
        raster.Resize(20, 10);
        var columns = Enumerable.Repeat(0xFFFFFF, 20).ToArray();

        raster.Stroke([2, 18], [5, 5], 1.4, columns, 1);

        // Центр пикселя в 0,5 от линии: 0,7 + 0,5 − 0,5 = 0,7 покрытия; следующий ряд (1,5 от линии) пуст.
        Assert.InRange(Alpha(raster.Pixels[4 * 20 + 10]), 177, 180);
        Assert.Equal(0, raster.Pixels[3 * 20 + 10]);
    }

    [Fact]
    public void Stroke_JointDoesNotDoubleOpacity()
    {
        var raster = new WaveRaster();
        raster.Resize(20, 20);
        var columns = Enumerable.Repeat(0xFFFFFF, 20).ToArray();

        // Ломаная возвращается по себе: пиксели под обоими отрезками закрашиваются один раз.
        raster.Stroke([2, 18, 2], [10, 10, 10], 2, columns, 0.5);

        Assert.InRange(Alpha(raster.Pixels[10 * 20 + 10]), 127, 128);
    }

    [Fact]
    public void Strokes_BlendOverEachOther()
    {
        var raster = new WaveRaster();
        raster.Resize(10, 10);
        var white = Enumerable.Repeat(0xFFFFFF, 10).ToArray();

        raster.Stroke([0, 10], [5, 5], 4, white, 0.5);
        raster.Stroke([0, 10], [5, 5], 4, white, 0.5);

        Assert.InRange(Alpha(raster.Pixels[5 * 10 + 5]), 190, 192);
    }

    [Fact]
    public void Columns_InterpolateBetweenStops_AndHoldEnds()
    {
        var columns = WaveRaster.Columns([(new Rgb(0, 0, 0), 0.25), (new Rgb(200, 100, 0), 0.75)], 4);

        Assert.Equal(0x000000, columns[0]);
        Assert.Equal(0x000000 | (50 << 16) | (25 << 8), columns[1]);
        Assert.Equal((150 << 16) | (75 << 8), columns[2]);
        Assert.Equal((200 << 16) | (100 << 8), columns[3]);
    }

    [Fact]
    public void Clear_EmptiesPicture()
    {
        var raster = new WaveRaster();
        raster.Resize(10, 10);
        raster.Stroke([0, 10], [5, 5], 4, Enumerable.Repeat(0xFFFFFF, 10).ToArray(), 1);

        raster.Clear();

        Assert.All(raster.Pixels, p => Assert.Equal(0, p));
    }
}
