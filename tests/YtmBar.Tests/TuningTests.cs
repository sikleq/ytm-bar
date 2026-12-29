using YtmBar.Core;

namespace YtmBar.Tests;

// Ползунки вместо вариантов (12.11.2026): старые настройки переносятся в те же числа, вид не меняется.
public sealed class TuningTests
{
    [Theory]
    [InlineData(BarsWidth.Narrow, 64)]
    [InlineData(BarsWidth.Medium, 104)]
    [InlineData(BarsWidth.Wide, 164)]
    public void OldBarsWidth_BecomesTheSamePoints(BarsWidth old, double points) =>
        Assert.Equal(points, Tuning.BarsWidth(new AppSettings { BarsWidth = old }));

    [Fact]
    public void Number_WinsOverOldChoice() =>
        Assert.Equal(220, Tuning.BarsWidth(new AppSettings { BarsWidth = BarsWidth.Narrow, BarsWidthDip = 220 }));

    [Theory]
    [InlineData(-5, Tuning.BarsWidthMin)]
    [InlineData(10000, Tuning.BarsWidthMax)]
    public void HandEditedNumbers_StayInBounds(double saved, double expected) =>
        Assert.Equal(expected, Tuning.BarsWidth(new AppSettings { BarsWidthDip = saved }));

    [Theory]
    [InlineData(BarsThickness.Thin, 2)]
    [InlineData(BarsThickness.Normal, 3)]
    [InlineData(BarsThickness.Thick, 4)]
    public void OldThickness_BecomesBarWidth(BarsThickness old, double width) =>
        Assert.Equal(width, BarsOptions.From(new AppSettings { BarsThickness = old }).BarWidth);

    [Theory]
    [InlineData(BarsSensitivity.Low, 0.75)]
    [InlineData(BarsSensitivity.Normal, 1.0)]
    [InlineData(BarsSensitivity.High, 1.35)]
    public void OldSensitivity_BecomesTheSameGain(BarsSensitivity old, double gain) =>
        Assert.Equal(gain, BarsOptions.From(new AppSettings { BarsSensitivity = old }).Gain, 3);

    // Прежние значения вида — точки, через которые идут ползунки: перенос старых настроек ничего не меняет на панели.
    [Theory]
    [InlineData(TintLevel.Off, null, null)]
    [InlineData(TintLevel.Weak, 0x1C, 0x08)]
    [InlineData(TintLevel.Medium, 0x4A, 0x14)]
    [InlineData(TintLevel.Strong, 0x7A, 0x28)]
    public void OldTint_GivesTheSameAlpha(TintLevel old, int? left, int? right)
    {
        var alpha = BlockTheme.From(new AppSettings { GlassWidgets = false, StandardTint = old }).TintAlpha;

        Assert.Equal(left, alpha?.Left);
        Assert.Equal(right, alpha?.Right);
    }

    [Theory]
    [InlineData(FillLevel.Light, true, 0x02)]
    [InlineData(FillLevel.Medium, true, 0x04)]
    [InlineData(FillLevel.Strong, true, 0x07)]
    [InlineData(FillLevel.Light, false, 0x0A)]
    [InlineData(FillLevel.Medium, false, 0x12)]
    [InlineData(FillLevel.Strong, false, 0x24)]
    public void OldFill_GivesTheSameAlpha(FillLevel old, bool glass, int alpha) =>
        Assert.Equal(alpha, BlockTheme.From(new AppSettings { GlassWidgets = glass, GlassFill = old, StandardFill = old }).FillAlpha);

    [Theory]
    [InlineData(CornerStyle.Small, 6, 4, 2)]
    [InlineData(CornerStyle.Medium, 9, 4, 3)]
    [InlineData(CornerStyle.Capsule, 20, 16, 6)]
    public void OldCorners_GiveTheSameRadii(CornerStyle old, double radius, double cover, double inset)
    {
        var theme = BlockTheme.From(new AppSettings { GlassCorners = old });

        Assert.Equal((radius, cover, inset), (theme.Radius, theme.CoverRadius, theme.ContentInset));
    }

    [Fact]
    public void BetweenOldChoices_ValuesLieBetween()
    {
        var weak = BlockTheme.From(new AppSettings { GlassWidgets = false, StandardTintPercent = 33 }).TintAlpha!.Value.Left;
        var half = BlockTheme.From(new AppSettings { GlassWidgets = false, StandardTintPercent = 50 }).TintAlpha!.Value.Left;
        var medium = BlockTheme.From(new AppSettings { GlassWidgets = false, StandardTintPercent = 67 }).TintAlpha!.Value.Left;

        Assert.True(weak < half && half < medium);
    }

    // Старый файл настроек (до ползунков) читается, и числа берутся из прежних вариантов.
    [Fact]
    public void OldSettingsFile_KeepsItsLook()
    {
        var file = TestFiles.File("old-look");
        File.WriteAllText(file, """{"GlassWidgets":false,"StandardTint":"Strong","StandardCorners":"Capsule","BarsWidth":"Wide","BarsThickness":"Thin"}""");

        var loaded = new SettingsStore(file).Load();

        Assert.Equal(100, Tuning.Tint(loaded, glass: false));
        Assert.Equal(Tuning.RadiusCapsule, Tuning.Radius(loaded, glass: false));
        Assert.Equal(164, Tuning.BarsWidth(loaded));
        Assert.Equal(2, Tuning.BarWidth(loaded));
    }

    [Fact]
    public void LavaUnderGlass_HidesOnlyAtZero()
    {
        Assert.Null(YtmBar.Shell.BlockLook.LavaOpacity(0));
        Assert.Equal(0.7, YtmBar.Shell.BlockLook.LavaOpacity(67)!.Value, 3);
        Assert.True(YtmBar.Shell.BlockLook.LavaOpacity(10) > 0);
    }
}
