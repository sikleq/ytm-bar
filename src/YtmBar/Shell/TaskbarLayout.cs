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
    /// Сколько полоски ждут, когда трей вырос и наехал на них. Win+Shift+S на время расширяет трей на 28 px, и полоски ездили
    /// туда и обратно (журнал 01.11.2026: держится 1–8 с). Если трей вырос надолго, полоски уступят.
    /// </summary>
    public static readonly TimeSpan TrayGrowthHold = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Сколько трей должен простоять без изменений, прежде чем полоски вернутся вплотную к нему. Значок, который то появляется,
    /// то исчезает, гонял их туда и обратно: 4410 переездов за полтора месяца (журнал 15.11–29.12.2026).
    /// </summary>
    public static readonly TimeSpan TrayReturnHold = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Ищет свободный промежуток между элементами панели. Сначала промежуток, где виджет стоит сейчас, затем прямо
    /// перед треем, если там помещается желаемая ширина, иначе самый широкий, где помещается минимальная.
    /// Виджет занимает желаемую ширину (или сколько есть, но не меньше минимальной); у трея прижимается к трею,
    /// в остальных промежутках влево.
    /// </summary>
    /// <returns>Место виджета или null, если места нет.</returns>
    /// <param name="current">
    /// Где виджет стоит сейчас. Пока его промежуток свободен, виджет остаётся в нём (может только подрасти или ужаться):
    /// при открытом «Пуске» Windows отдаёт неполный список кнопок, и без этого виджет прыгал бы в «освободившееся» место.
    /// </param>
    public static Span? FindSlot(Span frame, IEnumerable<Span> occupied, int trayLeft, int preferredWidth, int minWidth,
        Span? current = null)
    {
        var gaps = FreeGaps(frame, occupied);
        // Справа (к «Пуску» или трею) отступ маленький, как у полосок перед «^»: у этих кнопок свои поля.
        int Usable(Span gap) => gap.Width - Margin - TrayMargin;

        var home = current is { } c
            ? gaps.Where(g => g.Left <= c.Left && c.Right <= g.Right && Usable(g) >= minWidth).Cast<Span?>().FirstOrDefault()
            : null;
        // Неполный снимок: промежуток виджета вдруг дотянулся до трея, хотя виджет стоял у «Пуска» (значков в снимке
        // нет). Тогда виджет держит прежний левый край и только ужимается, а не уезжает к трею.
        if (home is { } h && current is { } cur && h.Right == trayLeft && cur.Right < trayLeft - TrayMargin)
        {
            var room = h.Right - TrayMargin - cur.Left;
            if (room >= minWidth)
                return new Span(cur.Left, cur.Left + Math.Min(preferredWidth, room));
        }
        // Главное место — первый слева промежуток (у погоды), где помещается желаемая ширина. Виджет, когда-то ушедший
        // к трею, возвращается туда, как только там просторно: 31.10.2026 при запуске значков было меньше, виджет встал
        // у трея, а полоски у погоды, и так простояли 4,5 часа.
        var leftmost = gaps.OrderBy(g => g.Left).Where(g => Usable(g) >= preferredWidth).Cast<Span?>().FirstOrDefault();
        if (home is { } atTray && atTray.Right == trayLeft && leftmost is { } l && l != atTray)
            home = null;
        Span? chosen = home
            ?? leftmost
            ?? gaps.Where(g => Usable(g) >= minWidth).OrderByDescending(g => g.Width).Cast<Span?>().FirstOrDefault();
        if (chosen is not { } gap)
            return null;

        // У трея виджет прижат к трею, в остальных промежутках — влево (к погоде), а не к «Пуску» (просьба владельца).
        var width = Math.Min(preferredWidth, Usable(gap));
        var left = gap.Right == trayLeft ? gap.Right - TrayMargin - width : gap.Left + Margin;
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

    /// <summary>
    /// Самая широкая ширина полосок не больше <paramref name="wanted"/>, с которой им есть место (шаг 4 пикселя);
    /// null — нет места даже для <paramref name="min"/>. Так блок сам ужимается, когда на панели тесно, а ползунок
    /// ширины знает свой предел.
    /// </summary>
    public static int? FitBarsWidth(Span frame, IReadOnlyList<Span> occupied, int trayLeft, Span? widget, int wanted, int min,
        Core.BarsPlacement placement)
    {
        const int step = 4;
        for (var width = wanted; width >= min; width -= step)
        {
            if (FindBarsSlot(frame, occupied, trayLeft, widget, width, placement) is not null)
                return width;
        }
        return FindBarsSlot(frame, occupied, trayLeft, widget, min, placement) is not null ? min : null;
    }

    /// <summary>
    /// Оставить полоски на прежнем месте или переставить. Прежнее место держится, пока свободно (чтобы не прыгать при
    /// неполном снимке панели), но место у трея важнее: если полоски когда-то ушли в другой промежуток, потому что
    /// у трея было тесно, они возвращаются, как только там освободилось.
    /// </summary>
    /// <param name="overTrayFor">Сколько времени прежнее место уже заходит на трей (см. <see cref="RanIntoTray"/>).</param>
    /// <param name="trayCalmFor">Сколько трей не менялся; null — считать спокойным. До <see cref="TrayReturnHold"/> полоски не
    /// придвигаются на небольшой сдвиг (не шире самих полосок); из другого промежутка возвращаются сразу.</param>
    public static Span? KeepOrMoveBars(Span? previous, bool previousStillFree, Span? fresh, int trayLeft, TimeSpan overTrayFor = default,
        TimeSpan? trayCalmFor = null)
    {
        if (previous is { } p && RanIntoTray(p, trayLeft) && overTrayFor < TrayGrowthHold)
            return previous;
        if (fresh is { } f && f.Right == trayLeft - TrayMargin)
        {
            var smallShift = previous is { } was && f.Left > was.Left && f.Left - was.Left <= f.Width;
            return smallShift && previousStillFree && trayCalmFor < TrayReturnHold ? previous : fresh;
        }
        return previous is not null && previousStillFree ? previous : fresh;
    }

    /// <summary>Трей вырос влево и заходит на это место.</summary>
    public static bool RanIntoTray(Span span, int trayLeft) => span.Right > trayLeft - TrayMargin && span.Left < trayLeft;

    /// <summary>
    /// Элемент стоит на самой панели: перекрывает её по высоте хотя бы наполовину. Подсказки и окна, всплывающие
    /// над панелью, этого не делают, даже если они высокие.
    /// </summary>
    public static bool SitsOnBar(double top, double bottom, int barTop, int barBottom) =>
        Math.Min(bottom, barBottom) - Math.Max(top, barTop) >= (barBottom - barTop) / 2.0;

    /// <summary>
    /// То, что заходит в трей, считается частью трея: подсветка нажатой «^» на несколько пикселей шире кнопки
    /// и вылезает левее трея (запись 30.10.2026: 1628–1674 при трее с 1636), из-за чего полоски уезжали.
    /// </summary>
    public static Span ClipToTray(Span span, int trayLeft) =>
        span.Right > trayLeft && span.Left < trayLeft ? new Span(trayLeft, span.Right) : span;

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
