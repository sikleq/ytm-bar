namespace YtmBar.Core;

/// <summary>Путь одного пятна по блоку: три точки по кругу, координаты в долях блока, движение с плавным замедлением у каждой точки.</summary>
public sealed record LavaPath(TimeSpan Period, IReadOnlyList<(double X, double Y)> Points)
{
    /// <summary>
    /// Где пятно через <paramref name="elapsed"/> от начала. Та же кривая, что у анимации (SineEase, EaseInOut на каждом отрезке),
    /// поэтому вид, созданный заново на паузе или на новой песне, продолжает с той же точки.
    /// </summary>
    public (double X, double Y) At(TimeSpan elapsed)
    {
        var part = (elapsed.TotalSeconds % Period.TotalSeconds) / Period.TotalSeconds * Points.Count;
        var index = Math.Min((int)part, Points.Count - 1);
        var eased = (1 - Math.Cos(Math.PI * (part - index))) / 2;
        var (from, to) = (Points[index], Points[(index + 1) % Points.Count]);
        return (from.X + (to.X - from.X) * eased, from.Y + (to.Y - from.Y) * eased);
    }
}

/// <summary>
/// Лавовая лампа за стеклом: цвета обложки медленно плавают по блоку разными путями, расходятся и сливаются. Периоды взаимно простые,
/// поэтому узор долго не повторяется и не выглядит кругом (вариант, выбранный владельцем 01.11.2026).
/// </summary>
public static class LavaLamp
{
    public static readonly IReadOnlyList<LavaPath> Paths =
    [
        new(TimeSpan.FromSeconds(19), [(0.09, 0.10), (0.65, 0.60), (0.89, 0.00)]),
        new(TimeSpan.FromSeconds(23), [(0.83, 0.65), (0.35, 0.05), (0.51, 0.75)]),
        new(TimeSpan.FromSeconds(29), [(0.53, -0.05), (0.93, 0.70), (0.21, 0.50)]),
    ];

    /// <summary>Цвет каждого пятна: самые заметные цвета обложки; если их меньше, чем пятен, они повторяются.</summary>
    public static IReadOnlyList<Rgb> Colors(IReadOnlyList<Rgb> palette) =>
        palette.Count == 0 ? [] : Paths.Select((_, i) => palette[i % palette.Count]).ToList();
}
