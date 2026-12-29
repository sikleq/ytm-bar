namespace YtmBar.Core;

/// <summary>
/// Затемнение под названием песни, когда под блоком лава: без него имя исполнителя терялось на ярком воске (макеты 29.12.2026).
/// Цвет затемнения противоположен цвету текста: на светлой панели это осветление.
/// </summary>
public static class WidgetShade
{
    /// <summary>Непрозрачность, с которой имя исполнителя читается даже на белом воске (контраст не ниже 4,5).</summary>
    public const double Full = 0.6;
    /// <summary>Насколько видно имя исполнителя: 90 % цвета текста.</summary>
    public const byte ArtistAlpha = 0xE6;
    // С этой видимости лавы затемнение полное; слабая лава сама по себе не мешает, и чёрная плашка на ней была бы лишней.
    private const double FullFrom = 0.7;

    /// <param name="lava">Насколько видна лава, 0..1 (<c>BlockLook.Lava</c>).</param>
    public static double Opacity(double lava) => Full * Math.Clamp(lava / FullFrom, 0, 1);
}
