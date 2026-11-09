namespace YtmBar.Core;

/// <summary>Набор кнопок одного места (виджет, всплывающий плеер, окно): какие есть, сколько частей и обычная раскладка.</summary>
public sealed record ButtonSet(IReadOnlyList<string> All, int ZoneCount, string DefaultText);

/// <summary>
/// Какие кнопки где стоят и в каком порядке (редактор во вкладке настроек, просьба владельца 09.11.2026).
/// Хранится строкой: части через «;», кнопки через «,», «|» — разделитель. Чего нет ни в одной части, то убрано.
/// </summary>
public sealed class ButtonLayout
{
    public const string Separator = "|";
    /// <summary>Номер «части» для убранных кнопок.</summary>
    public const int Hidden = -1;

    private ButtonLayout(ButtonSet set, IReadOnlyList<IReadOnlyList<string>> zones)
    {
        Set = set;
        Zones = zones;
    }

    public ButtonSet Set { get; }
    public IReadOnlyList<IReadOnlyList<string>> Zones { get; }

    /// <summary>Убранные кнопки, в обычном порядке.</summary>
    public IReadOnlyList<string> HiddenButtons => Set.All.Where(id => !Zones.Any(z => z.Contains(id))).ToList();

    public IReadOnlyList<string> In(int zone) => zone == Hidden ? HiddenButtons : Zones[zone];

    /// <summary>Неизвестные кнопки и повторы отбрасываются; пустая или битая строка даёт обычную раскладку.</summary>
    public static ButtonLayout Parse(ButtonSet set, string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Count(c => c == ';') != set.ZoneCount - 1)
            text = set.DefaultText;
        var seen = new HashSet<string>();
        // Повтор остаётся там, где кнопка встретилась первой (строка читается слева направо).
        var zones = text.Split(';').Select(part => (IReadOnlyList<string>)Clean(set, part, seen)).ToList();
        return new ButtonLayout(set, zones);
    }

    private static List<string> Clean(ButtonSet set, string part, HashSet<string> seen)
    {
        var list = new List<string>();
        foreach (var raw in part.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (raw == Separator)
                list.Add(Separator);
            else if (set.All.Contains(raw) && seen.Add(raw))
                list.Add(raw);
        }
        return Tidy(list);
    }

    // Разделители по краям и два подряд ничего не разделяют.
    private static List<string> Tidy(List<string> list)
    {
        var tidy = new List<string>();
        foreach (var id in list)
        {
            if (id == Separator && (tidy.Count == 0 || tidy[^1] == Separator))
                continue;
            tidy.Add(id);
        }
        if (tidy.Count > 0 && tidy[^1] == Separator)
            tidy.RemoveAt(tidy.Count - 1);
        return tidy;
    }

    public string Format() => string.Join(';', Zones.Select(z => string.Join(',', z)));

    /// <summary>
    /// Перенести кнопку: <paramref name="fromIndex"/> — её место в части <paramref name="from"/>, <paramref name="toIndex"/> — место вставки
    /// в части <paramref name="to"/> (до перемещения). Разделитель из убранных добавляется новый, в убранные — удаляется.
    /// </summary>
    public ButtonLayout Move(string id, int from, int fromIndex, int to, int toIndex)
    {
        var zones = Zones.Select(z => z.ToList()).ToList();
        if (from != Hidden)
        {
            var source = zones[from];
            if (fromIndex < 0 || fromIndex >= source.Count || source[fromIndex] != id)
                return this;
            source.RemoveAt(fromIndex);
            if (from == to && toIndex > fromIndex)
                toIndex--;
        }
        else if (id != Separator && !HiddenButtons.Contains(id))
        {
            return this;
        }
        if (to != Hidden)
            zones[to].Insert(Math.Clamp(toIndex, 0, zones[to].Count), id);
        return new ButtonLayout(Set, zones.Select(z => (IReadOnlyList<string>)Tidy(z)).ToList());
    }
}

/// <summary>Кнопки виджета на панели задач: часть 0 — в блоке названия при наведении, часть 1 — блок кнопок.</summary>
public static class WidgetButtons
{
    public const int HoverZone = 0;
    public const int MainZone = 1;
    public const string Like = "like";
    public const string Mix = "mix";
    public const string Clip = "clip";
    public const string Copy = "copy";
    public const string History = "history";
    public const string Dislike = "dislike";
    public const string Previous = "previous";
    public const string Play = "play";
    public const string Next = "next";

    /// <summary>Как было до редактора. Лайк и дизлайк по краям: рядом их легко перепутать (просьба владельца 01.11.2026).</summary>
    public const string DefaultText = "like,|,mix,clip,copy,history,|,dislike;previous,play,next";

    public static readonly ButtonSet Set = new([Like, Mix, Clip, Copy, History, Dislike, Previous, Play, Next], 2, DefaultText);

    public static ButtonLayout Parse(string? text) => ButtonLayout.Parse(Set, text);

    public static ButtonLayout Default => Parse(DefaultText);
}

/// <summary>Кнопки всплывающего плеера: 0 — верх справа от названия, 1 — слева внизу, 2 — середина (таблетка), 3 — справа внизу.</summary>
public static class FlyoutButtons
{
    public const string Like = "like";
    public const string Pin = "pin";
    public const string Dislike = "dislike";
    public const string Volume = "volume";
    public const string Mix = "mix";
    public const string Shuffle = "shuffle";
    public const string Previous = "previous";
    public const string Play = "play";
    public const string Next = "next";
    public const string Repeat = "repeat";
    public const string Copy = "copy";
    public const string Clip = "clip";
    public const string Open = "open";

    public const string DefaultText = "like,|,pin,|,dislike;volume,mix;shuffle,previous,play,next,repeat;copy,clip,open";

    public static readonly ButtonSet Set = new(
        [Like, Pin, Dislike, Volume, Mix, Shuffle, Previous, Play, Next, Repeat, Copy, Clip, Open], 4, DefaultText);

    public static ButtonLayout Parse(string? text) => ButtonLayout.Parse(Set, text);
}

/// <summary>
/// Кнопки программы на сайте в окне: 0 — слева от кнопок плеера, 1 — справа от них, 2 — справа в панели перед кнопками сайта,
/// 3 — верхняя панель сайта. Перемешать и повтор — кнопки самого сайта, их можно только переставить или убрать.
/// </summary>
public static class PageButtons
{
    public const string Shuffle = "shuffle";
    public const string Repeat = "repeat";
    public const string SeekBack = "seekBack";
    public const string SeekForward = "seekForward";
    public const string Mix = "mix";
    public const string Clip = "clip";
    public const string Queue = "queue";
    public const string Lyrics = "lyrics";
    public const string History = "history";

    // Черта между кнопками программы и кнопками сайта справа ставится сама: в строке разделитель с краю не хранится.
    public const string DefaultText = "shuffle,seekBack;seekForward,repeat;mix,clip,|,queue,lyrics;history";

    public static readonly ButtonSet Set = new([Shuffle, Repeat, SeekBack, SeekForward, Mix, Clip, Queue, Lyrics, History], 4, DefaultText);

    public static ButtonLayout Parse(string? text) => ButtonLayout.Parse(Set, text);
}
