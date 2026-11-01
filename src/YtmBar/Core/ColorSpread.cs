namespace YtmBar.Core;

/// <summary>
/// Свои цвета визуализатора: цвета слева направо и длина каждого в процентах, вместе 100. В настройках строка
/// «FF5C93,FFB35C,2DA52D|20,50,30»; без части после «|» все цвета одной длины (так хранились настройки до 01.11.2026).
/// </summary>
public sealed record ColorSpread(IReadOnlyList<Rgb> Colors, IReadOnlyList<int> Lengths)
{
    /// <summary>Короче цвет почти не виден, и ручку было бы не поймать.</summary>
    public const int MinLength = 5;
    // Соседние цвета перетекают на такой доле более короткого из них, в каждую сторону от границы. Остальная часть длины чистого цвета.
    private const double BlendShare = 0.35;

    public static ColorSpread Even(IReadOnlyList<Rgb> colors)
    {
        var lengths = colors.Select(_ => colors.Count == 0 ? 0 : 100 / colors.Count).ToArray();
        if (lengths.Length > 0)
            lengths[^1] += 100 - lengths.Sum();
        return new ColorSpread(colors, lengths);
    }

    public static ColorSpread Parse(string saved)
    {
        var colors = CoverColors.Parse(saved);
        var parts = saved.Split('|');
        if (parts.Length < 2)
            return Even(colors);
        var lengths = parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => int.TryParse(p, out var v) ? v : -1).ToArray();
        return lengths.Length == colors.Count && lengths.Sum() == 100 && lengths.All(l => l >= MinLength)
            ? new ColorSpread(colors, lengths)
            : Even(colors);
    }

    public string Format() => $"{CoverColors.Format(Colors)}|{string.Join(",", Lengths)}";

    /// <summary>Где кончается каждый цвет, кроме последнего, в процентах от начала.</summary>
    public IReadOnlyList<int> Boundaries()
    {
        var sum = 0;
        return Lengths.SkipLast(1).Select(l => sum += l).ToList();
    }

    /// <summary>Точки градиента: долями всей ширины, 0..1. Между границами цвет чистый, поэтому длина видна на самом деле.</summary>
    public IReadOnlyList<(Rgb Color, double Offset)> Stops()
    {
        if (Colors.Count == 0)
            return [];
        var stops = new List<(Rgb, double)> { (Colors[0], 0) };
        var edge = 0;
        for (var i = 0; i + 1 < Colors.Count; i++)
        {
            edge += Lengths[i];
            var blend = Math.Min(Lengths[i], Lengths[i + 1]) * BlendShare;
            stops.Add((Colors[i], (edge - blend) / 100));
            stops.Add((Colors[i + 1], (edge + blend) / 100));
        }
        stops.Add((Colors[^1], 1));
        return stops;
    }

    /// <summary>Сдвинуть границу между цветами <paramref name="boundary"/> и следующим; оба остаются не короче <see cref="MinLength"/>.</summary>
    public ColorSpread WithBoundary(int boundary, int percent)
    {
        var lengths = Lengths.ToArray();
        var before = lengths.Take(boundary).Sum();
        var both = lengths[boundary] + lengths[boundary + 1];
        lengths[boundary] = Math.Clamp(percent - before, MinLength, both - MinLength);
        lengths[boundary + 1] = both - lengths[boundary];
        return this with { Lengths = lengths };
    }

    /// <summary>Переставить цвет; его длина едет вместе с ним.</summary>
    public ColorSpread MoveColor(int from, int to)
    {
        var colors = Colors.ToList();
        var lengths = Lengths.ToList();
        var (color, length) = (colors[from], lengths[from]);
        colors.RemoveAt(from);
        lengths.RemoveAt(from);
        colors.Insert(to, color);
        lengths.Insert(to, length);
        return new ColorSpread(colors, lengths);
    }

    /// <summary>Добавить цвет в конец: место отдаёт самый длинный цвет.</summary>
    public ColorSpread WithColor(Rgb color)
    {
        var lengths = Lengths.ToList();
        var longest = lengths.IndexOf(lengths.Max());
        var half = lengths[longest] / 2;
        lengths[longest] -= half;
        lengths.Add(half);
        return new ColorSpread([.. Colors, color], lengths);
    }

    /// <summary>Убрать цвет: его место забирает сосед.</summary>
    public ColorSpread WithoutColor(int index)
    {
        var colors = Colors.ToList();
        var lengths = Lengths.ToList();
        lengths[index > 0 ? index - 1 : 1] += lengths[index];
        colors.RemoveAt(index);
        lengths.RemoveAt(index);
        return new ColorSpread(colors, lengths);
    }

    public ColorSpread WithColorAt(int index, Rgb color)
    {
        var colors = Colors.ToList();
        colors[index] = color;
        return this with { Colors = colors };
    }
}
