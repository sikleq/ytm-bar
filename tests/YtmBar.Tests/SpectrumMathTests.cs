using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class SpectrumMathTests
{
    private const int SampleRate = 48000;
    private const int FftSize = 2048;

    private static double[] ToneAt(double hz, double magnitude)
    {
        var bins = new double[FftSize / 2];
        bins[(int)Math.Round(hz / ((double)SampleRate / FftSize))] = magnitude;
        return bins;
    }

    [Fact]
    public void ToBandsDb_PutsLowToneInFirstBands_AndHighToneInLastBands()
    {
        var bands = new double[16];

        SpectrumMath.ToBandsDb(ToneAt(60, 1), SampleRate, FftSize, bands);
        var low = Array.IndexOf(bands, bands.Max());
        SpectrumMath.ToBandsDb(ToneAt(12000, 1), SampleRate, FftSize, bands);
        var high = Array.IndexOf(bands, bands.Max());

        Assert.True(low <= 2, $"60 Гц попал в полосу {low}");
        Assert.True(high >= 13, $"12 кГц попал в полосу {high}");
    }

    [Fact]
    public void ToBandsDb_LiftsHighBands_ForPinkMusicSpectrum()
    {
        var bands = new double[16];
        SpectrumMath.ToBandsDb(ToneAt(125, 1), SampleRate, FftSize, bands);
        var low = bands.Max();
        SpectrumMath.ToBandsDb(ToneAt(8000, 1), SampleRate, FftSize, bands);
        var high = bands.Max();

        // Одинаковая громкость, 6 октав разницы: высокая полоса выше примерно на 6 × 4,5 = 27 дБ.
        Assert.InRange(high - low, 20, 34);
    }

    private static double[] Levels(BandContrast contrast, double db, double referenceDb)
    {
        var levels = new double[1];
        contrast.Apply([db], referenceDb, levels);
        return levels;
    }

    [Fact]
    public void BandContrast_MovesFar_OnBeatsOfDenseSong()
    {
        // Плотная песня: полоса ходит между -20 и -8 дБ. По общей шкале это 29% высоты.
        var contrast = new BandContrast();
        var low = 0.0;
        var high = 0.0;
        for (var frame = 0; frame < 60; frame++)
        {
            var level = Levels(contrast, frame % 2 == 0 ? -20 : -8, -6)[0];
            if (frame % 2 == 0)
                low = level;
            else
                high = level;
        }

        Assert.True(high - low > 0.5, $"тихо {low:F2}, громко {high:F2}");
    }

    [Fact]
    public void BandContrast_StaysLow_WhenBandIsFarBelowReference()
    {
        // Почти пустая часть спектра: шум 3 дБ на -44 дБ не должен прыгать во всю высоту.
        var contrast = new BandContrast();
        var top = 0.0;
        for (var frame = 0; frame < 60; frame++)
            top = Math.Max(top, Levels(contrast, frame % 2 == 0 ? -47 : -44, -6)[0]);

        Assert.True(top < 0.1, $"уровень {top:F2}");
    }

    [Fact]
    public void BandContrast_DoesNotJump_WhenSoundIsSteady()
    {
        // Ровный звук с дрожью 1 дБ остаётся почти ровным: размах меньше минимального.
        var contrast = new BandContrast();
        var levels = Enumerable.Range(0, 60).Select(f => Levels(contrast, f % 2 == 0 ? -10 : -11, -6)[0]).ToList();

        Assert.True(levels.Max() - levels.Min() < 0.15, $"разброс {levels.Max() - levels.Min():F2}");
    }

    [Fact]
    public void ToBandsDb_GivesSilenceFloor_WhenNoSound()
    {
        var bands = new double[8];

        SpectrumMath.ToBandsDb(new double[FftSize / 2], SampleRate, FftSize, bands);

        Assert.All(bands, b => Assert.True(b < -80));
    }

    [Theory]
    [InlineData(-10, -10, 1.0)]
    [InlineData(-31, -10, 0.5)]
    [InlineData(-80, -10, 0.0)]
    [InlineData(0, -10, 1.0)]
    public void Level_IsRelativeToReference(double bandDb, double referenceDb, double expected) =>
        Assert.Equal(expected, SpectrumMath.Level(bandDb, referenceDb), 3);

    [Fact]
    public void NextReference_JumpsUp_AndDecaysSlowly()
    {
        Assert.Equal(-5, SpectrumMath.NextReference(-20, -5));
        Assert.Equal(-20.15, SpectrumMath.NextReference(-20, -40), 3);
        Assert.Equal(-60, SpectrumMath.NextReference(-60, -90));
    }
}
