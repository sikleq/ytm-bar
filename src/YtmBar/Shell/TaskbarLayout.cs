namespace YtmBar.Shell;

/// <summary>Отрезок по горизонтали в экранных пикселях.</summary>
public readonly record struct Span(int Left, int Right)
{
    public int Width => Right - Left;
}

/// <summary>Выбор места для виджета на панели задач. Чистая логика, без Win32.</summary>
public static class TaskbarLayout
{
    public const int Margin = 6;
    public const int TrayMargin = 2;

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
    /// <param name="current">
    /// Где виджет стоит сейчас. Пока его промежуток свободен, виджет остаётся в нём (может только подрасти или ужаться):
    /// при открытом «Пуске» Windows отдаёт неполный список кнопок, и без этого виджет прыгал бы в «освободившееся» место.
    /// </param>
    public static Span? FindSlot(Span frame, IEnumerable<Span> occupied, int trayLeft, int preferredWidth, int minWidth,
        int reserve = 0, Span? current = null)
    {
        var gaps = FreeGaps(frame, occupied);
        int Usable(Span gap) => gap.Width - 2 * Margin - reserve;

        var home = current is { } c
            ? gaps.Where(g => g.Left <= c.Left && c.Right <= g.Right && Usable(g) >= minWidth).Cast<Span?>().FirstOrDefault()
            : null;
        // В своём промежутке виджет держит прежний левый край и только подрастает или ужимается справа,
        // а не выравнивается заново: если промежуток вдруг стал шире (неполный снимок), виджет не прыгает.
        if (home is { } h && current is { } cur)
        {
            var room = h.Right - Margin - reserve - cur.Left;
            if (room >= minWidth)
                return new Span(cur.Left, cur.Left + Math.Min(preferredWidth, room));
        }
        var trayGap = gaps.Where(g => g.Right == trayLeft).Cast<Span?>().FirstOrDefault();
        Span? chosen = home
            ?? (trayGap is { } t && Usable(t) >= preferredWidth
                ? t
                : gaps.Where(g => Usable(g) >= minWidth).OrderByDescending(g => g.Width).Cast<Span?>().FirstOrDefault());
        if (chosen is not { } gap)
            return null;

        var width = Math.Min(preferredWidth, Usable(gap));
        var left = gap.Right == trayLeft ? gap.Right - Margin - width : gap.Left + Margin;
        return new Span(left, left + width);
    }

    /// <summary>
    /// Место для полосок. «Рядом с виджетом»: сразу справа от виджета, если там свободно.
    /// Иначе (и для «у трея») прямо перед треем, а если и там тесно, в самом широком свободном промежутке.
    /// </summary>
    public static Span? FindBarsSlot(Span frame, IEnumerable<Span> occupied, int trayLeft, Span? widget, int width,
        Core.BarsPlacement placement)
    {
        if (placement == Core.BarsPlacement.Hidden)
            return null;
        var all = occupied.ToList();
        if (widget is { } w)
            all.Add(w);
        var gaps = FreeGaps(frame, all);

        if (placement == Core.BarsPlacement.NextToWidget && widget is { } wd)
        {
            var candidate = new Span(wd.Right + Margin / 2, wd.Right + Margin / 2 + width);
            if (gaps.Any(g => g.Left <= candidate.Left && candidate.Right <= g.Right - Margin))
                return candidate;
        }

        // У трея зазор меньше обычного: у кнопки «^» трея свои поля, и обычный отступ выглядел дырой.
        if (gaps.FirstOrDefault(g => g.Right == trayLeft) is { Width: var trayGapWidth } && trayGapWidth - Margin - TrayMargin >= width)
            return new Span(trayLeft - TrayMargin - width, trayLeft - TrayMargin);

        var widest = gaps.Where(g => g.Width - 2 * Margin >= width).OrderByDescending(g => g.Width).FirstOrDefault();
        return widest.Width > 0 ? new Span(widest.Left + Margin, widest.Left + Margin + width) : null;
    }

    /// <summary>Место всё ещё свободно: целиком внутри одного свободного промежутка.</summary>
    public static bool StillFree(Span span, Span frame, IEnumerable<Span> occupied) =>
        FreeGaps(frame, occupied).Any(g => g.Left <= span.Left && span.Right <= g.Right);

    /// <summary>Место группы делится на виджет (слева) и блок громкости (справа, через зазор gap).</summary>
    public static (Span Widget, Span Volume) SplitGroup(Span group, int volumeWidth, int gap) =>
        (new Span(group.Left, group.Right - volumeWidth - gap), new Span(group.Right - volumeWidth, group.Right));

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
