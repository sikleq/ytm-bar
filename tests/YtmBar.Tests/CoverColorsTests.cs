using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class CoverColorsTests
{
    [Fact]
    public void Palette_DropsDullColors_WhenCoverHasVividOne()
    {
        // Большие бледные заливки и маленькое яркое пятно.
        var cover = Patches((0x6E, 0x6E, 0x46, 45), (0x7A, 0x5C, 0x40, 40), (0xFF, 0x2E, 0x88, 15));

        var colors = CoverColors.Palette(cover);

        var color = Assert.Single(colors);
        Assert.True(color.R > color.G, color.ToHex());
    }

    [Fact]
    public void Palette_KeepsColors_WhenWholeCoverIsMuted()
    {
        var cover = Patches((0x6E, 0x6E, 0x46, 50), (0x46, 0x5A, 0x7A, 50));

        Assert.Equal(2, CoverColors.Palette(cover).Count);
    }

    private static byte[] Patches(params (byte R, byte G, byte B, int Percent)[] patches)
    {
        var pixels = new List<byte>();
        foreach (var (r, g, b, percent) in patches)
        {
            for (var i = 0; i < percent * 4; i++)
                pixels.AddRange([b, g, r, 255]);
        }
        return pixels.ToArray();
    }

    private static byte[] Pixels(params (Rgb Color, int Count)[] parts) =>
        parts.SelectMany(p => Enumerable.Repeat(new byte[] { p.Color.B, p.Color.G, p.Color.R, 255 }, p.Count).SelectMany(x => x)).ToArray();

    private static IReadOnlyList<Rgb> Pick(byte[] cover) => CoverColors.ForBars(CoverColors.Palette(cover));

    private static double Saturation(Rgb c)
    {
        var max = Math.Max(c.R, Math.Max(c.G, c.B));
        return max == 0 ? 0 : (max - Math.Min(c.R, Math.Min(c.G, c.B))) / (double)max;
    }

    [Fact]
    public void Pick_FindsEveryMainHueOfCover()
    {
        var cover = Pixels((new Rgb(200, 30, 40), 400), (new Rgb(20, 60, 200), 300), (new Rgb(30, 160, 60), 200),
            (new Rgb(230, 180, 20), 150), (new Rgb(10, 10, 10), 900));

        var colors = Pick(cover);

        Assert.Equal(4, colors.Count);
        Assert.Contains(colors, c => c.R > 200 && c.G < 120 && c.B < 120);  // красный
        Assert.Contains(colors, c => c.B > 200 && c.R < 120);               // синий
        Assert.Contains(colors, c => c.G > 200 && c.R < 120 && c.B < 160);  // зелёный
    }

    [Fact]
    public void Pick_AddsNeighbourHues_WhenCoverHasOneColor()
    {
        var cover = Pixels((new Rgb(80, 10, 20), 100), (new Rgb(5, 5, 5), 300));

        var colors = Pick(cover);

        Assert.Equal(3, colors.Count);
        Assert.Equal(colors.Count, colors.Distinct().Count());
    }

    [Fact]
    public void Pick_MakesColorsBrightAndSaturated()
    {
        // Тёмно-бордовый и бледно-голубой: на полосках должны стать сочными.
        var cover = Pixels((new Rgb(80, 10, 20), 300), (new Rgb(150, 170, 200), 300));

        foreach (var color in Pick(cover))
        {
            Assert.True(Math.Max(color.R, Math.Max(color.G, color.B)) >= 250, $"цвет {color} тусклый");
            Assert.True(Saturation(color) >= 0.6, $"цвет {color} бледный");
        }
    }

    [Fact]
    public void Pick_ReturnsNothing_ForGreyCover()
    {
        var cover = Pixels((new Rgb(120, 120, 120), 500), (new Rgb(30, 30, 30), 500));

        Assert.Empty(Pick(cover));
    }

    [Fact]
    public void Pick_IgnoresRareSpecks()
    {
        // Красная обложка и три зелёных пикселя-случайности: зелёного в полосках быть не должно.
        var cover = Pixels((new Rgb(220, 20, 20), 900), (new Rgb(20, 200, 20), 3));

        Assert.DoesNotContain(Pick(cover), c => c.G > c.R && c.G > c.B);
    }

    // Было: стекло брало первые два цвета по кругу оттенков, и розовый, последний на круге, не попадал (01.11.2026).
    [Fact]
    public void Palette_PutsPinkPatchInFront_WhenRestOfCoverIsDull()
    {
        var cover = Pixels((new Rgb(120, 60, 50), 500), (new Rgb(60, 90, 110), 300), (new Rgb(255, 60, 150), 80), (new Rgb(8, 8, 8), 300));

        var colors = CoverColors.Palette(cover);

        Assert.True(IsPink(colors[0]), $"первый цвет {colors[0]}");
    }

    [Fact]
    public void Palette_KeepsPink_NextToSimilarDarkRed()
    {
        var cover = Pixels((new Rgb(120, 15, 25), 600), (new Rgb(255, 150, 200), 100));

        Assert.Contains(CoverColors.Palette(cover), IsPink);
    }

    [Fact]
    public void Palette_AddsNoInventedColors_WhenCoverHasOne()
    {
        var cover = Pixels((new Rgb(80, 10, 20), 100), (new Rgb(5, 5, 5), 300));

        Assert.Single(CoverColors.Palette(cover));
    }

    [Fact]
    public void Palette_GivesSameResult_ForSameCover()
    {
        var cover = Pixels((new Rgb(200, 30, 40), 400), (new Rgb(20, 60, 200), 300), (new Rgb(30, 160, 60), 200));

        Assert.Equal(CoverColors.Palette(cover), CoverColors.Palette(cover));
    }

    [Fact]
    public void LookAlike_True_ForSameColorsInOtherOrder() =>
        Assert.True(CoverColors.LookAlike([new Rgb(255, 60, 40), new Rgb(100, 140, 210)], [new Rgb(100, 142, 208), new Rgb(252, 64, 40)]));

    // Первой у песни бывает серая заглушка или кадр видео: настоящая обложка должна сменить цвет (01.11.2026 оставалось серебро).
    [Fact]
    public void LookAlike_False_WhenColorsAppearOrDiffer()
    {
        Assert.False(CoverColors.LookAlike([], [new Rgb(255, 60, 40)]));
        Assert.False(CoverColors.LookAlike([new Rgb(255, 60, 40)], [new Rgb(40, 90, 255)]));
    }

    [Fact]
    public void ForBars_LeavesSilverOfMonochromeCoverAlone() => Assert.Equal(CoverTint.Silver, CoverColors.ForBars(CoverTint.Silver));

    private static bool IsPink(Rgb c) => c.R > 200 && c.B > c.G && c.B > 90;

    [Fact]
    public void ParseAndFormat_RoundTrip_SkippingBrokenParts()
    {
        var colors = CoverColors.Parse("FF5C93, #ffb35c,zzz,12");

        Assert.Equal("FF5C93,FFB35C", CoverColors.Format(colors));
    }
}
