namespace YtmBar.Core;

/// <summary>Цвет без прозрачности, 0..255 на канал.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public string ToHex() => $"{R:X2}{G:X2}{B:X2}";

    public static Rgb? FromHex(string hex)
    {
        hex = hex.Trim().TrimStart('#');
        return hex.Length == 6 && int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var v)
            ? new Rgb((byte)(v >> 16), (byte)(v >> 8), (byte)v)
            : null;
    }
}

/// <summary>Оттенок блоков: от первого цвета обложки ко второму; обложки нет — без оттенка.</summary>
public static class CoverTint
{
    public static (Rgb Left, Rgb Right)? Ends(IReadOnlyList<Rgb> colors) => colors.Count switch
    {
        0 => null,
        1 => (colors[0], colors[0]),
        _ => (colors[0], colors[1]),
    };

    /// <summary>
    /// Где цвет при перетекании туда и обратно: 0 — у своего торца, 1 — у противоположного. Та же кривая, что у анимации
    /// (SineEase, EaseInOut), поэтому вид, созданный заново на паузе или на новой песне, продолжает с той же точки.
    /// </summary>
    public static double DriftFraction(TimeSpan elapsed, TimeSpan oneWay) =>
        (1 - Math.Cos(Math.PI * elapsed.TotalSeconds / oneWay.TotalSeconds)) / 2;

    /// <summary>Холодный серебристый оттенок чёрно-белой обложки.</summary>
    public static readonly IReadOnlyList<Rgb> Silver = [new Rgb(208, 216, 228), new Rgb(150, 158, 172)];

    /// <summary>
    /// Цвета после новой обложки. Чёрно-белая обложка даёт серебро: чужой цвет прошлой песни выглядел ошибкой. Исключение:
    /// в мини-клипе чёрно-белой часто бывает только видеоверсия цветной песни, там цвет остаётся (просьбы владельца
    /// 01.11.2026). Пока новая обложка грузится, цветов нет, и остаётся прежний оттенок.
    /// </summary>
    public static IReadOnlyList<Rgb> Next(IReadOnlyList<Rgb> current, IReadOnlyList<Rgb> incoming, bool monochrome, bool mini)
    {
        if (monochrome)
            return mini && current.Count > 0 ? current : Silver;
        return incoming.Count == 0 ? current : incoming;
    }
}

/// <summary>
/// Яркие цвета обложки для разноцветных полосок. Пиксели раскладываются по 24 оттенкам, у каждого считается вес
/// (сколько пикселей и насколько они насыщенные); берутся самые весомые оттенки, не соседние друг с другом.
/// Цвета делаются насыщеннее и светлее, чтобы полоски были сочными на тёмной панели, и идут по кругу оттенков,
/// чтобы переход слева направо был плавным. Если оттенок на обложке один, к нему добавляются два соседних.
/// </summary>
public static class CoverColors
{
    public const int MaxColors = 6;
    private const int MinColors = 3;
    private const int HueBuckets = 24;
    private const double MinSaturation = 0.2;
    private const double MinValue = 0.2;
    private const double RareShare = 0.03;
    private const double NeighbourHueShift = 28;
    private const double TargetValue = 1.0;

    /// <summary>Свои цвета из настроек: «FF5C93,FFB35C» → список; неверные куски пропускаются.</summary>
    public static IReadOnlyList<Rgb> Parse(string list) =>
        list.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Rgb.FromHex).OfType<Rgb>().ToList();

    public static string Format(IEnumerable<Rgb> colors) => string.Join(",", colors.Select(c => c.ToHex()));

    /// <summary>Обложка чёрно-белая: цветных пикселей меньше 10%. Цветная надпись на чёрно-белом снимке её цветной не делает.</summary>
    public static bool IsMonochrome(ReadOnlySpan<byte> bgra)
    {
        var total = bgra.Length / 4;
        if (total == 0)
            return false;
        var colored = 0;
        for (var i = 0; i + 3 < bgra.Length; i += 4)
        {
            var max = Math.Max(bgra[i], Math.Max(bgra[i + 1], bgra[i + 2]));
            var min = Math.Min(bgra[i], Math.Min(bgra[i + 1], bgra[i + 2]));
            if (max >= MonochromeMinBrightness && max - min >= max * MonochromeMinSaturation)
                colored++;
        }
        return colored < total * MonochromeColoredShare;
    }

    private const int MonochromeMinBrightness = 40;
    private const double MonochromeMinSaturation = 0.25;
    private const double MonochromeColoredShare = 0.1;

    /// <param name="bgra">Пиксели обложки по 4 байта: B, G, R, A.</param>
    /// <returns>3..count цветов; пустой список, если обложка серая (тогда полоски берут обычный цвет).</returns>
    public static IReadOnlyList<Rgb> Pick(ReadOnlySpan<byte> bgra, int count = MaxColors)
    {
        var weight = new double[HueBuckets];
        var hueSum = new double[HueBuckets];
        var satSum = new double[HueBuckets];
        for (var i = 0; i + 3 < bgra.Length; i += 4)
        {
            var (hue, sat, val) = ToHsv(bgra[i + 2], bgra[i + 1], bgra[i]);
            if (sat < MinSaturation || val < MinValue)
                continue;
            var bucket = (int)(hue / 360 * HueBuckets) % HueBuckets;
            var w = sat * val;
            weight[bucket] += w;
            hueSum[bucket] += hue * w;
            satSum[bucket] += sat * w;
        }

        var picked = new List<int>();
        foreach (var bucket in Enumerable.Range(0, HueBuckets).Where(k => weight[k] > 0).OrderByDescending(k => weight[k]))
        {
            if (picked.Count == count)
                break;
            // Соседний оттенок почти такой же: берём следующий заметно другой.
            if (picked.Any(p => HueDistance(p, bucket) < 2))
                continue;
            // Совсем редкий оттенок — случайные пиксели, а не цвет обложки.
            if (picked.Count > 0 && weight[bucket] < weight[picked[0]] * RareShare)
                break;
            picked.Add(bucket);
        }
        if (picked.Count == 0)
            return [];

        var hues = picked.Select(k => (Hue: hueSum[k] / weight[k], Sat: satSum[k] / weight[k])).ToList();
        // Один-два оттенка: добавляем соседние, чтобы полоски всё равно переливались.
        var main = hues[0];
        for (var step = 1; hues.Count < MinColors; step++)
            hues.Add(((main.Hue + NeighbourHueShift * (step % 2 == 1 ? 1 : -1) * ((step + 1) / 2) + 360) % 360, main.Sat));

        return hues.OrderBy(h => h.Hue).Select(h => FromHsv(h.Hue, Juicy(h.Sat), TargetValue)).ToList();
    }

    // Бледные цвета обложки на полосках выглядят серыми: насыщенность поднимается, но не до кислотной.
    private static double Juicy(double sat) => Math.Clamp(0.55 + sat * 0.45, 0, 0.95);

    private static int HueDistance(int a, int b)
    {
        var d = Math.Abs(a - b);
        return Math.Min(d, HueBuckets - d);
    }

    private static (double Hue, double Sat, double Val) ToHsv(byte r, byte g, byte b)
    {
        var max = Math.Max(r, Math.Max(g, b)) / 255.0;
        var min = Math.Min(r, Math.Min(g, b)) / 255.0;
        var delta = max - min;
        var sat = max > 0 ? delta / max : 0;
        if (delta == 0)
            return (0, sat, max);
        var (rf, gf, bf) = (r / 255.0, g / 255.0, b / 255.0);
        var hue = max == rf ? 60 * (((gf - bf) / delta) % 6)
            : max == gf ? 60 * ((bf - rf) / delta + 2)
            : 60 * ((rf - gf) / delta + 4);
        return (hue < 0 ? hue + 360 : hue, sat, max);
    }

    private static Rgb FromHsv(double hue, double sat, double val)
    {
        var c = val * sat;
        var x = c * (1 - Math.Abs(hue / 60 % 2 - 1));
        var m = val - c;
        var (r, g, b) = (int)(hue / 60) switch
        {
            0 => (c, x, 0.0),
            1 => (x, c, 0.0),
            2 => (0.0, c, x),
            3 => (0.0, x, c),
            4 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        return new Rgb(ToByte(r + m), ToByte(g + m), ToByte(b + m));
    }

    private static byte ToByte(double v) => (byte)Math.Clamp(Math.Round(v * 255), 0, 255);
}
