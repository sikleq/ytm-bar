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

/// <summary>Оттенок блоков: от самого заметного цвета обложки ко второму; обложки нет — без оттенка.</summary>
public static class CoverTint
{
    public static (Rgb Left, Rgb Right)? Ends(IReadOnlyList<Rgb> colors) => colors.Count switch
    {
        0 => null,
        1 => (colors[0], colors[0]),
        _ => (colors[0], colors[1]),
    };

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
/// Цвета обложки. Пиксели группируются по близости цвета в Oklab, а не только по оттенку: тёмно-красный и розовый рядом на круге
/// оттенков, но глаз видит их разными. Группы идут по заметности: сколько места занимают и насколько цвет насыщенный, поэтому
/// яркое пятно не теряется рядом с большой тусклой заливкой. Раньше стекло брало первые два цвета по кругу оттенков, и розовый,
/// последний на круге, почти не попадал (просьба владельца 01.11.2026).
/// </summary>
public static class CoverColors
{
    public const int MaxColors = 6;
    private const int MinColors = 3;
    private const int ClusterCount = 10;
    private const int ClusterRounds = 6;
    // Серое и почти чёрное цветом обложки не считается.
    private const double MinChroma = 0.035;
    private const double MinLightness = 0.22;
    // Цвет вдвое с лишним бледнее самого яркого на этой обложке рядом с ним выглядит грязью, даже после подкраски. На сплошь
    // приглушённой обложке самый яркий сам бледный, поэтому её цвета остаются (жалоба владельца 01.11.2026: много тусклых).
    private const double MinChromaOfBest = 0.45;
    // Меньше 1% обложки — случайные пиксели, а не её цвет.
    private const double RareShare = 0.01;
    // Ближе этого, уже после приведения к виду блока, цвета для глаза одинаковые. Яркость весит вдвое меньше оттенка: иначе
    // жёлтая обложка занимала все места тремя почти одинаковыми жёлтыми.
    private const double MinDifference = 0.075;
    private const double LightnessWeight = 0.5;
    // Цвет лежит на тёмной панели почти прозрачным: тёмный стал бы не виден, белёсый выглядел бы туманом.
    private const double ShownMinLightness = 0.66;
    private const double ShownMaxLightness = 0.86;
    private const double ShownChromaBoost = 1.4;
    private const double ShownMinChroma = 0.1;
    private const double NeighbourHueShift = 28;
    private const double TargetValue = 1.0;

    /// <summary>Свои цвета из настроек: «FF5C93,FFB35C» → список; неверные куски пропускаются. Длины после «|» см. <see cref="ColorSpread"/>.</summary>
    public static IReadOnlyList<Rgb> Parse(string list) =>
        list.Split('|')[0].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Rgb.FromHex).OfType<Rgb>().ToList();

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
    /// <returns>Настоящие цвета обложки, самый заметный первым; пустой список, если обложка серая.</returns>
    public static IReadOnlyList<Rgb> Palette(ReadOnlySpan<byte> bgra, int count = MaxColors)
    {
        var total = bgra.Length / 4;
        var colored = new List<Oklab>(total);
        for (var i = 0; i + 3 < bgra.Length; i += 4)
        {
            var color = Oklab.From(bgra[i + 2], bgra[i + 1], bgra[i]);
            if (color.Chroma >= MinChroma && color.L >= MinLightness)
                colored.Add(color);
        }
        if (colored.Count == 0)
            return [];

        var groups = Clusters(colored).Where(c => c.Size >= total * RareShare).ToList();
        if (groups.Count == 0)
            return [];
        var minChroma = groups.Max(c => c.Center.Chroma) * MinChromaOfBest;
        var picked = new List<Oklab>();
        foreach (var (center, size) in groups.Where(c => c.Center.Chroma >= minChroma)
            .OrderByDescending(c => Notability(c.Center, c.Size / (double)total)))
        {
            var shown = Shown(center);
            if (picked.All(p => Difference(p, shown) >= MinDifference))
                picked.Add(shown);
            if (picked.Count == count)
                break;
        }
        return picked.Select(c => c.ToRgb()).ToList();
    }

    /// <summary>Цвета для полосок: сочнее и по кругу оттенков, чтобы переход был плавным; один-два цвета дополняются соседними.</summary>
    public static IReadOnlyList<Rgb> ForBars(IReadOnlyList<Rgb> palette)
    {
        var hsv = palette.Select(c => ToHsv(c.R, c.G, c.B)).ToList();
        // Серебро чёрно-белой обложки остаётся серебром.
        if (hsv.Count == 0 || hsv.All(c => c.Sat < NearlyGreySaturation))
            return palette;
        var hues = hsv.Select(c => (Hue: c.Hue, Sat: c.Sat)).ToList();
        var main = hues[0];
        for (var step = 1; hues.Count < MinColors; step++)
            hues.Add(((main.Hue + NeighbourHueShift * (step % 2 == 1 ? 1 : -1) * ((step + 1) / 2) + 360) % 360, main.Sat));
        return hues.OrderBy(h => h.Hue).Select(h => FromHsv(h.Hue, Juicy(h.Sat), TargetValue)).ToList();
    }

    private const double NearlyGreySaturation = 0.15;

    /// <summary>Одна и та же картинка в другом размере: главные цвета те же, порядок мог поменяться.</summary>
    public static bool LookAlike(IReadOnlyList<Rgb> a, IReadOnlyList<Rgb> b)
    {
        if (a.Count == 0 || b.Count == 0)
            return a.Count == b.Count;
        return a.Take(MainColors).All(x => b.Any(y => Close(x, y))) && b.Take(MainColors).All(y => a.Any(x => Close(x, y)));
    }

    private const int MainColors = 3;
    private const double SameColorDifference = 0.09;

    private static bool Close(Rgb a, Rgb b) => Difference(Oklab.From(a), Oklab.From(b)) < SameColorDifference;

    // Квадратный корень из доли: пятно вчетверо меньше проигрывает только вдвое, если цвет такой же яркий. Насыщенность важнее
    // места: без степени вторым цветом становилась коричневатая заливка, а не яркое пятно рядом.
    private static double Notability(Oklab color, double share) => Math.Sqrt(share) * Math.Pow(color.Chroma, 1.5);

    private static double Difference(Oklab a, Oklab b)
    {
        var (dl, da, db) = ((a.L - b.L) * LightnessWeight, a.A - b.A, a.B - b.B);
        return Math.Sqrt(dl * dl + da * da + db * db);
    }

    private static Oklab Shown(Oklab color) =>
        (color with { L = Math.Clamp(color.L, ShownMinLightness, ShownMaxLightness) })
        .WithChroma(Math.Max(color.Chroma * ShownChromaBoost, ShownMinChroma));

    // k-средних. Начальные центры — самые далёкие друг от друга цвета, без случайности: у одной обложки всегда один результат.
    private static List<(Oklab Center, int Size)> Clusters(List<Oklab> colors)
    {
        var centers = new List<Oklab> { colors.MaxBy(c => c.Chroma) };
        var nearest = colors.Select(c => c.DistanceTo(centers[0])).ToArray();
        while (centers.Count < ClusterCount)
        {
            var far = 0;
            for (var i = 1; i < nearest.Length; i++)
            {
                if (nearest[i] > nearest[far])
                    far = i;
            }
            if (nearest[far] == 0)
                break; // цветов меньше, чем групп
            centers.Add(colors[far]);
            for (var i = 0; i < nearest.Length; i++)
                nearest[i] = Math.Min(nearest[i], colors[i].DistanceTo(colors[far]));
        }

        var sizes = new int[centers.Count];
        for (var round = 0; round < ClusterRounds; round++)
        {
            var sums = new (double L, double A, double B)[centers.Count];
            Array.Clear(sizes);
            foreach (var color in colors)
            {
                var best = 0;
                var bestDistance = double.MaxValue;
                for (var k = 0; k < centers.Count; k++)
                {
                    var distance = color.DistanceTo(centers[k]);
                    if (distance < bestDistance)
                        (best, bestDistance) = (k, distance);
                }
                sizes[best]++;
                sums[best] = (sums[best].L + color.L, sums[best].A + color.A, sums[best].B + color.B);
            }
            for (var k = 0; k < centers.Count; k++)
            {
                if (sizes[k] > 0)
                    centers[k] = new Oklab(sums[k].L / sizes[k], sums[k].A / sizes[k], sums[k].B / sizes[k]);
            }
        }
        return centers.Select((c, k) => (c, sizes[k])).ToList();
    }

    // Бледные цвета обложки на полосках выглядят серыми: насыщенность поднимается, но не до кислотной.
    private static double Juicy(double sat) => Math.Clamp(0.55 + sat * 0.45, 0, 0.95);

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
