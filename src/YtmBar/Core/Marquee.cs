namespace YtmBar.Core;

/// <summary>Как бежать длинному названию: на сколько сдвинуться за круг и сколько это длится.</summary>
public sealed record MarqueePlan(double Distance, TimeSpan Hold, TimeSpan Total);

/// <summary>
/// Бегущая строка. Текст идёт по кругу, как лента конвейера: за ним через зазор следует он же, поэтому начало круга не отличить
/// от конца. Перед каждым кругом короткая остановка, чтобы успеть прочитать начало (просьба владельца 01.11.2026).
/// </summary>
public static class Marquee
{
    public const double Gap = 36;
    private const double DipPerSecond = 30;
    private static readonly TimeSpan HoldTime = TimeSpan.FromSeconds(2.5);

    /// <returns>Путь по кругу; null, если текст помещается и бежать незачем.</returns>
    public static MarqueePlan? For(double textWidth, double viewportWidth)
    {
        // Полпикселя запаса: из-за округления замера помещающийся текст мог бы побежать.
        if (viewportWidth <= 0 || textWidth <= viewportWidth + 0.5)
            return null;
        // Сдвиг на целое число: конец круга совпадает с началом до пикселя.
        var distance = Math.Ceiling(textWidth) + Gap;
        return new MarqueePlan(distance, HoldTime, HoldTime + TimeSpan.FromSeconds(distance / DipPerSecond));
    }
}
