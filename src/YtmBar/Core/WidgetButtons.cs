namespace YtmBar.Core;

/// <summary>
/// Набор кнопок одного места (виджет, всплывающий плеер, окно): какие есть, сколько частей и обычная раскладка.
/// <c>Rows</c>: части — ряды, их число меняется (конструктор всплывающего плеера), в рядах бывают растяжки.
/// </summary>
public sealed record ButtonSet(IReadOnlyList<string> All, int ZoneCount, string DefaultText, bool Rows = false);

/// <summary>
/// Какие кнопки где стоят и в каком порядке (редактор во вкладке настроек, просьба владельца 09.11.2026).
/// Хранится строкой: части через «;», кнопки через «,», «|» — разделитель. Чего нет ни в одной части, то убрано.
/// </summary>
public sealed class ButtonLayout
{
    public const string Separator = "|";
    /// <summary>Растяжка: занимает свободное место ряда, раздвигая соседей. Только в рядах, сколько угодно.</summary>
    public const string Spacer = "~";
    public const int MaxRows = 8;
    /// <summary>Метка единственного пустого ряда (всё убрано на полку).</summary>
    public const string EmptyRow = "-";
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
        if (string.IsNullOrWhiteSpace(text) || !CountFits(set, text.Count(c => c == ';') + 1) || set.Rows && HasForeignRow(set, text))
            text = set.DefaultText;
        var seen = new HashSet<string>();
        // Повтор остаётся там, где кнопка встретилась первой (строка читается слева направо).
        var zones = text.Split(';').Select(part => (IReadOnlyList<string>)Clean(set, part, seen)).ToList();
        return new ButtonLayout(set, zones);
    }

    // Ряд, где нет ни одной знакомой части, — битая строка, а не пустой ряд: пустой ряд записан пустым или меткой.
    private static bool HasForeignRow(ButtonSet set, string text) => text.Split(';').Any(part =>
    {
        var ids = part.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return ids.Length > 0 && !ids.Any(id => id is EmptyRow or Separator or Spacer || set.All.Contains(id));
    });

    private static bool CountFits(ButtonSet set, int zones) => set.Rows ? zones is >= 1 and <= MaxRows : zones == set.ZoneCount;

    /// <summary>Разделитель и растяжка не кончаются: их можно ставить сколько угодно раз.</summary>
    public static bool IsRepeatable(string id) => id is Separator or Spacer;

    private static List<string> Clean(ButtonSet set, string part, HashSet<string> seen)
    {
        var list = new List<string>();
        foreach (var raw in part.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (raw == Separator || raw == Spacer && set.Rows)
                list.Add(raw);
            else if (set.All.Contains(raw) && seen.Add(raw))
                list.Add(raw);
        }
        return Tidy(list);
    }

    // Разделители по краям и два подряд ничего не разделяют; две растяжки подряд — то же, что одна.
    // Растяжка с краю нужна: она прижимает кнопки к другому краю ряда.
    private static List<string> Tidy(List<string> list)
    {
        var tidy = new List<string>();
        foreach (var id in list)
        {
            if (id == Separator && (tidy.Count == 0 || tidy[^1] == Separator))
                continue;
            if (id == Spacer && tidy.Count > 0 && tidy[^1] == Spacer)
                continue;
            tidy.Add(id);
        }
        if (tidy.Count > 0 && tidy[^1] == Separator)
            tidy.RemoveAt(tidy.Count - 1);
        return tidy;
    }

    /// <summary>Новый пустой ряд внизу (не больше <see cref="MaxRows"/>).</summary>
    public ButtonLayout AddRow() => !Set.Rows || Zones.Count >= MaxRows
        ? this
        : new ButtonLayout(Set, Zones.Append([]).ToList());

    /// <summary>Убрать ряд; его кнопки уходят в убранные. Последний ряд остаётся.</summary>
    public ButtonLayout RemoveRow(int row) => !Set.Rows || Zones.Count <= 1 || row < 0 || row >= Zones.Count
        ? this
        : new ButtonLayout(Set, Zones.Where((_, i) => i != row).ToList());

    /// <summary>Один пустой ряд пишется <see cref="EmptyRow"/>: пустая строка значит «не настроено» и дала бы обычную раскладку.</summary>
    public string Format()
    {
        var text = string.Join(';', Zones.Select(z => string.Join(',', z)));
        return Set.Rows && text.Length == 0 ? EmptyRow : text;
    }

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
        else if (!IsRepeatable(id) && !HiddenButtons.Contains(id))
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

/// <summary>
/// Всплывающий плеер собирается из рядов (конструктор «ряды и ячейки», просьба владельца 09.11.2026): в любом ряду любые кнопки
/// и части — обложка, название, перемотка, фильтры микса — плюс разделители и растяжки. Обложка одна в ряду — крупная.
/// </summary>
public static class FlyoutButtons
{
    public const string Cover = "cover";
    public const string Title = "title";
    public const string Seek = "seek";
    public const string Chips = "chips";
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

    /// <summary>Части, которые сами занимают свободное место ряда, как растяжка.</summary>
    public static bool Stretches(string id) => id is Title or Seek or Chips or ButtonLayout.Spacer;

    /// <summary>Как плеер выглядел до конструктора.</summary>
    public const string DefaultText =
        "cover,title,like,|,pin,|,dislike;seek;volume,mix,~,shuffle,previous,play,next,repeat,~,copy,clip,open;chips";

    public static readonly ButtonSet Set = new(
        [Cover, Title, Seek, Chips, Like, Pin, Dislike, Volume, Mix, Shuffle, Previous, Play, Next, Repeat, Copy, Clip, Open],
        4, DefaultText, Rows: true);

    public static ButtonLayout Parse(string? text) => ButtonLayout.Parse(Set, text);

    /// <summary>
    /// Раскладка из настроек. Кто настраивал плеер до конструктора, получает свои кнопки в рядах: прежние четыре части
    /// (у названия, слева, посередине, справа) и выключенные перемотку и фильтры.
    /// </summary>
    public static ButtonLayout From(AppSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.FlyoutRows))
            return Parse(settings.FlyoutRows);
        var old = (settings.FlyoutButtons ?? "").Split(';');
        if (old.Length != 4)
            return Parse(DefaultText);
        var rows = new List<string> { Join(Cover, Title, old[0]) };
        if (settings.FlyoutSeek)
            rows.Add(Seek);
        rows.Add(Join(old[1], ButtonLayout.Spacer, old[2], ButtonLayout.Spacer, old[3]));
        if (settings.FlyoutChips)
            rows.Add(Chips);
        return Parse(string.Join(';', rows));
    }

    private static string Join(params string[] parts) => string.Join(',', parts.Where(p => p.Length > 0));

    /// <summary>
    /// Какие ячейки ряда стоят на общей «таблетке», как в прежнем плеере: «играть» и подряд идущие кнопки по обе стороны
    /// до разделителя, растяжки, обложки или растягиваемой части. Без «играть» в ряду таблетки нет.
    /// </summary>
    public static (int Start, int End)? PillRange(IReadOnlyList<string> row)
    {
        var play = -1;
        for (var i = 0; i < row.Count; i++)
            if (row[i] == Play)
                play = i;
        if (play < 0)
            return null;
        static bool IsButton(string id) => id != Cover && id != ButtonLayout.Separator && !Stretches(id);
        var (start, end) = (play, play);
        while (start > 0 && IsButton(row[start - 1]))
            start--;
        while (end < row.Count - 1 && IsButton(row[end + 1]))
            end++;
        return (start, end);
    }

    /// <summary>Обложка одна в ряду (растяжки не в счёт) — крупная, во всю ширину.</summary>
    public static bool IsBigCover(IReadOnlyList<string> row) =>
        row.Contains(Cover) && row.All(id => id == Cover || id == ButtonLayout.Spacer);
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
