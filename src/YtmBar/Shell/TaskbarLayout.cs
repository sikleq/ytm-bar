namespace YtmBar.Shell;

/// <summary>Отрезок по горизонтали в экранных пикселях.</summary>
public readonly record struct Span(int Left, int Right)
{
    public int Width => Right - Left;
}

/// <summary>Выбор места для виджета на панели задач. Чистая логика, без Win32.</summary>
public static class TaskbarLayout
{
    public const int Margin = 8;

    /// <summary>
    /// Ищет свободный промежуток между элементами панели. Сначала промежуток прямо перед треем,
    /// если там помещается желаемая ширина, иначе самый широкий, где помещается минимальная.
    /// У трея виджет прижимается вправо (к трею), в остальных промежутках влево.
    /// </summary>
    /// <param name="reserve">
    /// Запас со стороны значков приложений: значки стоят по центру и сдвигаются на полкнопки,
    /// когда открывается или закрывается программа. Запас не даёт виджету заехать на них до следующей проверки.
    /// </param>
    /// <returns>Место виджета или null, если места нет.</returns>
    public static Span? FindSlot(Span frame, IEnumerable<Span> occupied, int trayLeft, int preferredWidth, int minWidth,
        int reserve = 0)
    {
        var gaps = FreeGaps(frame, occupied);
        int Usable(Span gap) => gap.Width - 2 * Margin - reserve;

        var trayGap = gaps.Where(g => g.Right == trayLeft).Cast<Span?>().FirstOrDefault();
        Span? chosen = trayGap is { } t && Usable(t) >= preferredWidth
            ? t
            : gaps.Where(g => Usable(g) >= minWidth).OrderByDescending(g => g.Width).Cast<Span?>().FirstOrDefault();
        if (chosen is not { } gap)
            return null;

        var width = Math.Min(preferredWidth, Usable(gap));
        var left = gap.Right == trayLeft ? gap.Right - Margin - width : gap.Left + Margin;
        return new Span(left, left + width);
    }

    public static IReadOnlyList<Span> FreeGaps(Span frame, IEnumerable<Span> occupied)
    {
        var gaps = new List<Span>();
        var cursor = frame.Left;
        foreach (var o in occupied.Where(o => o.Right > frame.Left && o.Left < frame.Right).OrderBy(o => o.Left))
        {
            if (o.Left > cursor)
                gaps.Add(new Span(cursor, o.Left));
            cursor = Math.Max(cursor, o.Right);
        }
        if (frame.Right > cursor)
            gaps.Add(new Span(cursor, frame.Right));
        return gaps;
    }
}
