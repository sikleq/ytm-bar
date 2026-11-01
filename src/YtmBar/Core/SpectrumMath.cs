namespace YtmBar.Core;

/// <summary>
/// Движение полос под музыку. Плотно сведённая песня держит каждую полосу почти на одной громкости: удар в 6 дБ при шкале
/// 42 дБ двигал полосу на 14% высоты, и полоски казались стоящими (жалоба владельца 01.11.2026). Поэтому у каждой полосы
/// свой недавний размах громкости: внутри него уровень меняется от <see cref="RestShare"/> до 1, а общая шкала задаёт потолок,
/// чтобы пустая часть спектра не прыгала от шума.
/// </summary>
public sealed class BandContrast
{
    /// <summary>Какая часть потолка остаётся у полосы в самой тихой точке её размаха.</summary>
    public const double RestShare = 0.2;
    /// <summary>Размах меньше этого считается ровным звуком, а не движением: иначе дрожь в 1 дБ шла бы на всю высоту.</summary>
    public const double MinSpanDb = 9;
    private const double DriftDbPerFrame = 0.12;

    private double[] _floor = [];
    private double[] _ceiling = [];

    public void Apply(ReadOnlySpan<double> bandsDb, double referenceDb, Span<double> levels)
    {
        if (_floor.Length != bandsDb.Length)
        {
            _floor = bandsDb.ToArray();
            _ceiling = bandsDb.ToArray();
        }
        for (var i = 0; i < bandsDb.Length; i++)
        {
            var db = bandsDb[i];
            _floor[i] = Math.Min(db, _floor[i] + DriftDbPerFrame);
            _ceiling[i] = Math.Max(db, _ceiling[i] - DriftDbPerFrame);
            var span = Math.Max(_ceiling[i] - _floor[i], MinSpanDb);
            var motion = Math.Clamp((db - _floor[i]) / span, 0, 1);
            levels[i] = SpectrumMath.Level(db, referenceDb) * (RestShare + (1 - RestShare) * motion);
        }
    }
}

/// <summary>Перевод спектра (амплитуды бинов FFT) в уровни 0..1 для N полос. Чистая математика, без звука.</summary>
public static class SpectrumMath
{
    public const double MinHz = 40;
    public const double MaxHz = 16000;
    /// <summary>Полоса на столько децибел тише самой громкой за последнее время рисуется пустой.</summary>
    public const double RangeDb = 42;
    /// <summary>
    /// Поправка на «розовый» спектр музыки: каждая октава выше 1 кГц тише примерно на 3–6 дБ, и правая часть
    /// полосок пустовала. +4,5 дБ на октаву относительно 1 кГц выравнивают картинку.
    /// </summary>
    public const double TiltDbPerOctave = 4.5;
    private const double TiltPivotHz = 1000;
    private const double SilenceDb = -90;

    /// <summary>
    /// Делит диапазон 40 Гц – 16 кГц на полосы по логарифму (как слышит ухо) и берёт в каждой
    /// самый громкий бин. Пустая полоса (бинов меньше одного) берёт ближайший бин.
    /// </summary>
    public static void ToBandsDb(ReadOnlySpan<double> magnitudes, int sampleRate, int fftSize, Span<double> bandsDb)
    {
        var binHz = (double)sampleRate / fftSize;
        var count = bandsDb.Length;
        var ratio = Math.Pow(MaxHz / MinHz, 1.0 / count);
        for (var b = 0; b < count; b++)
        {
            var lowHz = MinHz * Math.Pow(ratio, b);
            var highHz = lowHz * ratio;
            var lo = Math.Clamp((int)Math.Floor(lowHz / binHz), 1, magnitudes.Length - 1);
            var hi = Math.Clamp((int)Math.Ceiling(highHz / binHz), lo + 1, magnitudes.Length);
            var peak = 0.0;
            for (var i = lo; i < hi; i++)
                peak = Math.Max(peak, magnitudes[i]);
            var centerHz = Math.Sqrt(lowHz * highHz);
            var tilt = TiltDbPerOctave * Math.Log2(centerHz / TiltPivotHz);
            bandsDb[b] = peak > 0 ? 20 * Math.Log10(peak) + tilt : SilenceDb;
        }
    }

    /// <summary>Уровень 0..1 относительно опорной громкости (самой громкой полосы за последнее время).</summary>
    public static double Level(double bandDb, double referenceDb) =>
        Math.Clamp(1 - (referenceDb - bandDb) / RangeDb, 0, 1);

    /// <summary>
    /// Опорная громкость: сразу поднимается до громкой полосы и медленно опускается,
    /// чтобы тихие песни тоже заполняли полоски, а громкие не упирались в потолок.
    /// </summary>
    public static double NextReference(double referenceDb, double loudestDb, double decayDbPerFrame = 0.15, double floorDb = -60) =>
        Math.Max(Math.Max(loudestDb, referenceDb - decayDbPerFrame), floorDb);
}
