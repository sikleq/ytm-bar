namespace YtmBar.Core;

/// <summary>
/// Числовые настройки вида вместо прежних вариантов «слабо / средне / сильно» (ползунки во вкладке, 12.11.2026).
/// Число в настройках пустое, пока его не тронули: тогда оно берётся из прежнего варианта, поэтому старые настройки
/// переносятся как были, ничего не сбрасывается. Точки переноса совпадают с прежними значениями вида.
/// </summary>
public static class Tuning
{
    public const double BarsWidthMin = 40;
    public const double BarsWidthMax = 400;
    public const double BarWidthMin = 1;
    public const double BarWidthMax = 8;
    public const double GainMin = 50;
    public const double GainMax = 200;
    public const double RadiusMin = 2;

    /// <summary>Выше половины высоты блока (40) скруглять нечего: это уже капсула.</summary>
    public const double RadiusCapsule = 20;

    /// <summary>Ширина визуализатора в точках.</summary>
    public static double BarsWidth(AppSettings s) => Math.Clamp(s.BarsWidthDip ?? s.BarsWidth switch
    {
        Core.BarsWidth.Medium => 104,
        Core.BarsWidth.Wide => 164,
        _ => 64,
    }, BarsWidthMin, BarsWidthMax);

    /// <summary>Толщина полосы в точках, 1–8.</summary>
    public static double BarWidth(AppSettings s) => Math.Clamp(Math.Round(s.BarsBarWidth ?? s.BarsThickness switch
    {
        BarsThickness.Thin => 2,
        BarsThickness.Thick => 4,
        _ => 3,
    }), BarWidthMin, BarWidthMax);

    /// <summary>Чувствительность в процентах: 100 — уровни как есть.</summary>
    public static double Gain(AppSettings s) => Math.Clamp(s.BarsGainPercent ?? s.BarsSensitivity switch
    {
        BarsSensitivity.Low => 75,
        BarsSensitivity.High => 135,
        _ => 100,
    }, GainMin, GainMax);

    /// <summary>Заметность оттенка обложки (у стекла — лавы под ним), 0–100.</summary>
    public static double Tint(AppSettings s, bool glass) =>
        Math.Clamp((glass ? s.GlassTintPercent : s.StandardTintPercent) ?? (glass ? s.GlassTint : s.StandardTint) switch
        {
            TintLevel.Weak => 33,
            TintLevel.Medium => 67,
            TintLevel.Strong => 100,
            _ => 0,
        }, 0, 100);

    /// <summary>Насколько видна лава под блоками, 0–100 (у обеих тем одна; число то же, что было у «лавы под стеклом»).</summary>
    public static double LavaVisibility(AppSettings s) => Tuning.Tint(s, glass: true);

    /// <summary>Толщина стекла или заметность стандартного блока, 0–100.</summary>
    public static double Fill(AppSettings s, bool glass) =>
        Math.Clamp((glass ? s.GlassFillPercent : s.StandardFillPercent) ?? (glass ? s.GlassFill : s.StandardFill) switch
        {
            FillLevel.Medium => 50,
            FillLevel.Strong => 100,
            _ => 0,
        }, 0, 100);

    /// <summary>Скругление углов в точках; <see cref="RadiusCapsule"/> — капсула.</summary>
    public static double Radius(AppSettings s, bool glass) =>
        Math.Clamp((glass ? s.GlassRadius : s.StandardRadius) ?? (glass ? s.GlassCorners : s.StandardCorners) switch
        {
            CornerStyle.Small => 6,
            CornerStyle.Medium => 9,
            _ => RadiusCapsule,
        }, RadiusMin, RadiusCapsule);

    /// <summary>Значение по точкам (x по возрастанию) с прямыми между ними; за краями — крайнее.</summary>
    public static double Lerp(double x, params (double X, double Y)[] points)
    {
        if (x <= points[0].X)
            return points[0].Y;
        for (var i = 1; i < points.Length; i++)
        {
            if (x <= points[i].X)
            {
                var (x0, y0) = points[i - 1];
                var (x1, y1) = points[i];
                return y0 + (y1 - y0) * (x - x0) / (x1 - x0);
            }
        }
        return points[^1].Y;
    }
}
