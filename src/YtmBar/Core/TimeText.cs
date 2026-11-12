namespace YtmBar.Core;

/// <summary>Перемотка, пока зажата кнопка «следующий» или «предыдущий».</summary>
public static class HoldSeek
{
    public const int TickMs = 300;
    /// <summary>Сначала 10 секунд песни за секунду удержания, после трёх секунд удержания вдвое быстрее.</summary>
    private const int SlowStepSeconds = 3;
    private const int FastStepSeconds = 6;
    private const int FastAfterTicks = 10;

    /// <summary>Куда перемотать на этом шаге. До самого конца не доходит: песня закончилась бы и переключилась.</summary>
    public static int Next(int position, int direction, int tick, int duration)
    {
        var step = tick >= FastAfterTicks ? FastStepSeconds : SlowStepSeconds;
        return Math.Clamp(position + direction * step, 0, Math.Max(0, duration - 1));
    }
}

/// <summary>Значение ползунка под курсором. Ручка не выходит за края, поэтому её центр ходит от половины ручки до width минус половина.</summary>
public static class SeekPosition
{
    /// <summary>Какая часть песни прошла, 0..1.</summary>
    public static double Fraction(int position, int duration) =>
        duration <= 0 ? 0 : Math.Clamp((double)position / duration, 0, 1);

    public static double ValueAt(double x, double width, double thumb, double maximum) =>
        width <= thumb ? 0 : Math.Clamp((x - thumb / 2) / (width - thumb), 0, 1) * maximum;

    /// <summary>Секунда песни под курсором на полоске прогресса без ползунка (виджет): край слева — начало, справа — конец.</summary>
    public static int SecondAt(double x, double width, int duration) =>
        duration <= 0 ? 0 : (int)Math.Round(ValueAt(x, width, 0, duration));

    public const int MaxGlideFrames = 15;

    /// <summary>
    /// Сколько кадров в секунду нужно линии прогресса, чтобы проехать <paramref name="fraction"/> длины за секунду: по кадру
    /// на пиксель, не меньше одного и не больше 15. Каждый кадр прозрачного окна на панели стоит 1,5–3 млн тактов, а линия
    /// трёхминутной песни в виджете шириной 400 пикселей сдвигается на 2 пикселя в секунду: 15 кадров были впустую (12.11.2026).
    /// </summary>
    public static int GlideFrames(double fraction, double widthPixels) =>
        double.IsFinite(fraction) && double.IsFinite(widthPixels)
            ? (int)Math.Clamp(Math.Ceiling(Math.Abs(fraction) * widthPixels), 1, MaxGlideFrames)
            : 1;
}

public static class TimeText
{
    /// <summary>Секунды как на сайте: 0:07, 3:45, 1:02:03.</summary>
    public static string Format(int seconds)
    {
        if (seconds < 0)
            seconds = 0;
        var t = TimeSpan.FromSeconds(seconds);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }
}
