using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using YtmBar.Core;
using Entry = YtmBar.Shell.SettingsEntry;

namespace YtmBar.Shell;

/// <summary>
/// Пункты настроек и меню из них: тёмное WPF-меню у виджета, полосок и значка в трее (закрывается при клике в любом месте,
/// даже когда приложение не активно). Те же пункты показывает вкладка настроек в окне (<see cref="SettingsView"/>).
/// </summary>
public sealed class SettingsMenu(SettingsService settings, Action showWindow, Action exitApp, Action editBarsColors,
    Action showHistory, Action showSettings, Action openDataFolder, Func<BarsMode, FrameworkElement?> barsPreview, EditorScene scene,
    SleepControl? sleep = null)
{
    /// <summary>Вкладка ловит новое сочетание клавиш: на это время прежние сочетания выключаются.</summary>
    public Action<bool> SuspendHotkeys { get; set; } = _ => { };

    /// <summary>Раздел вкладки, под которым показана версия программы.</summary>
    public string AboutSectionTitle => "Программа";

    /// <summary>Раздел с рисунками виджета, всплывающего плеера, окна и визуализатора.</summary>
    public const string LookSectionTitle = "Кнопки и вид";

    /// <summary>Открыть меню у курсора (виджет). Меню собирается заново, чтобы галочки были свежими.</summary>
    public void ShowAtCursor() =>
        Open(SettingsEntries()
            .Append(Entry.Separator)
            .Append(new Entry("Все настройки…", Click: showSettings))
            .Concat(Footer().Skip(1)));

    /// <summary>Правый щелчок по полоскам: только их настройки.</summary>
    public void ShowBarsMenu() => Open(BarsEntries(settings.Current));

    /// <summary>Разделы вкладки настроек.</summary>
    public IReadOnlyList<SettingsSection> Sections()
    {
        var current = settings.Current;
        return
        [
            // Вся настройка вида одним разделом (просьба владельца 09.11.2026): у каждого места свой рисунок и свои пункты.
            // Отдельного раздела «Оформление» нет: тема блоков настраивается у виджета, под его рисунком (просьба 09.11.2026).
            new SettingsSection(LookSectionTitle, [], Icon: "Icon.DashboardCustomize", Parts:
            [
                // Блок громкости, перемотка и фильтры микса убираются перетаскиванием на полку, как кнопки (просьба владельца 09.11.2026).
                // Под выбором темы показаны настройки только выбранной (в меню по правому щелчку — обеих).
                new SettingsSection("Виджет",
                [
                    new Entry(ThemeChoiceTitle, Choice: true, Children:
                    [
                        new Entry("Стеклянная", current.GlassWidgets, () => settings.Update(s => s with { GlassWidgets = true })),
                        new Entry("Стандартная", !current.GlassWidgets, () => settings.Update(s => s with { GlassWidgets = false })),
                    ]),
                    current.GlassWidgets
                        ? new Entry("Стеклянная тема", Children: GlassBlockEntries(current))
                        : new Entry("Стандартная тема", Children: StandardEntries(current)),
                ], () => ButtonLayoutDrawings.Widget(settings, scene), Icon: "Icon.CallToAction"),
                new SettingsSection("Всплывающий плеер", [], () => ButtonLayoutDrawings.Flyout(settings, scene), Icon: "Icon.PictureInPictureAlt"),
                // Стекло окна работает только со стеклянной темой: со стандартной пункта нет.
                new SettingsSection("Окно программы", current.GlassWidgets ? [GlassPageEntry(current)] : [],
                    () => ButtonLayoutDrawings.Page(settings, scene), Icon: "Icon.Web"),
                // Стиль выбирают плитки над пунктами: тот же выбор кнопками ниже был бы повтором.
                new SettingsSection("Визуализатор", BarsViewEntries(current), () => new BarsEditor(settings, barsPreview), Icon: "Icon.GraphicEq"),
            ]),
            new SettingsSection("Воспроизведение",
            [
                Toggle("Включать клип, а не трек", current.ShowVideo, s => s with { ShowVideo = !s.ShowVideo }),
                Toggle("Мини-экран поверх всех окон", current.MiniOnTop, s => s with { MiniOnTop = !s.MiniOnTop }),
                .. SleepEntries(),
                new Entry(HotkeysTitle, Children:
                [
                    Toggle("Работают в любой программе", current.HotkeysEnabled, s => s with { HotkeysEnabled = !s.HotkeysEnabled }),
                    .. HotkeyMap.Actions.Select(a => new Entry(a.Text, Enabled: current.HotkeysEnabled,
                        Value: HotkeyMap.Get(current, a.Action),
                        Capture: value => settings.Update(s => HotkeyMap.Set(s, a.Action, value)))),
                ]),
            ], Icon: "Icon.PlayCircle"),
            new SettingsSection(AboutSectionTitle,
            [
                AutostartEntry(current),
                new Entry("История действий", Click: showHistory),
                new Entry("Папка с журналом и настройками", Click: openDataFolder),
            ], Icon: "Icon.Info"),
        ];
    }

    /// <summary>
    /// Меню значка в трее: сверху песня и управление плеером (<paramref name="head"/>, текст «-» — разделитель),
    /// ниже настройки подменю и общие пункты. То же тёмное меню, что у виджета.
    /// </summary>
    public void ShowTrayMenu(IEnumerable<TrayItem> head) =>
        Open(head.Select(h => h.Text == "-" ? Entry.Separator : new Entry(h.Text, Click: h.Click, Enabled: h.Enabled))
            .Append(Entry.Separator)
            .Append(new Entry("Настройки", Children: SettingsEntries().ToList()))
            .Concat(Footer().Skip(1)));

    private IEnumerable<Entry> Footer() =>
    [
        Entry.Separator,
        new Entry("История действий…", Click: showHistory),
        new Entry("Открыть YTM Bar", Click: showWindow),
        new Entry("Выход", Click: exitApp),
    ];

    private static void Open(IEnumerable<SettingsEntry> entries)
    {
        var menu = new ContextMenu
        {
            Style = (Style)Application.Current.FindResource("DarkContextMenu"),
            Placement = PlacementMode.MousePoint,
            StaysOpen = false,
        };
        foreach (var entry in entries)
            menu.Items.Add(ToWpf(entry));
        menu.IsOpen = true;
        MenuCloser.Attach(menu);
    }

    /// <summary>Окно «История действий» (пункт меню трея).</summary>
    public void ShowHistory() => showHistory();

    private IEnumerable<Entry> SettingsEntries()
    {
        var current = settings.Current;
        yield return new Entry("Визуализатор", Children: BarsEntries(current));
        yield return ThemeGroup(current);
        yield return Toggle("Блок громкости на панели", current.ShowVolumeBlock, s => s with { ShowVolumeBlock = !s.ShowVolumeBlock });
        yield return Toggle("Включать клип, а не трек", current.ShowVideo, s => s with { ShowVideo = !s.ShowVideo });
        foreach (var entry in SleepEntries())
            yield return entry;
        yield return AutostartEntry(current);
    }

    public const string ThemeChoiceTitle = "Тема блоков на панели задач";
    public const string HotkeysTitle = "Горячие клавиши";
    public const string SleepTitle = "Таймер сна";

    // Таймер живёт до выхода из программы, в настройках не хранится.
    private IEnumerable<Entry> SleepEntries()
    {
        if (sleep is null)
            yield break;
        var choice = sleep.Timer.Choice;
        var left = sleep.Timer.Remaining(DateTime.Now) is { } remaining ? $", осталось {Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes))} мин" : "";
        yield return new Entry(SleepTitle + left, Choice: true, Children: new (SleepChoice Value, string Text)[]
            {
                (SleepChoice.Off, "Выключен"),
                (SleepChoice.Minutes15, "15 минут"),
                (SleepChoice.Minutes30, "30 минут"),
                (SleepChoice.Minutes60, "1 час"),
                (SleepChoice.EndOfTrack, "До конца песни"),
            }
            .Select(o => new Entry(o.Text, choice == o.Value, () => sleep.Timer.Set(o.Value, DateTime.Now, sleep.VideoId())))
            .ToList());
    }

    private IReadOnlyList<SettingsEntry> BarsEntries(AppSettings current) =>
        [
            StyleGroup(current.BarsMode),
            ColorGroup(current.BarsPalette),
            Group("Ширина", current.BarsWidth, (s, v) => s with { BarsWidth = v },
                (BarsWidth.Narrow, "Узкие"),
                (BarsWidth.Medium, "Средние"),
                (BarsWidth.Wide, "Широкие")),
            new Entry("Тонкая настройка", Children:
            [
                ThicknessGroup(current.BarsThickness),
                SensitivityGroup(current.BarsSensitivity),
                Toggle("Пики над полосами", current.BarsPeaks, s => s with { BarsPeaks = !s.BarsPeaks }),
                Toggle("Свечение линий", current.BarsGlow, s => s with { BarsGlow = !s.BarsGlow }),
            ]),
            PlacementGroup(current.BarsPlacement),
            Entry.Separator,
            Toggle("Уменьшить", current.BarsCollapsed, s => s with { BarsCollapsed = !s.BarsCollapsed }),
        ];

    // Во вкладке: стиль выбирают плитки, «Уменьшить» — кнопка в углу рисунка (BarsEditor). Размеры вместе, звук и эффекты вместе
    // (просьба владельца 09.11.2026). В меню по правому щелчку — прежний порядок.
    private IReadOnlyList<SettingsEntry> BarsViewEntries(AppSettings current) =>
        [
            ColorGroup(current.BarsPalette),
            new Entry("Размер", Children:
            [
                Group("Ширина блока", current.BarsWidth, (s, v) => s with { BarsWidth = v },
                    (BarsWidth.Narrow, "Узкий"),
                    (BarsWidth.Medium, "Средний"),
                    (BarsWidth.Wide, "Широкий")),
                ThicknessGroup(current.BarsThickness),
            ]),
            new Entry("Звук и эффекты", Children:
            [
                SensitivityGroup(current.BarsSensitivity),
                Toggle("Пики над полосами", current.BarsPeaks, s => s with { BarsPeaks = !s.BarsPeaks }),
                Toggle("Свечение линий", current.BarsGlow, s => s with { BarsGlow = !s.BarsGlow }),
            ]),
            PlacementGroup(current.BarsPlacement),
        ];

    private Entry ThicknessGroup(BarsThickness current) =>
        Group("Толщина полос", current, (s, v) => s with { BarsThickness = v },
            (BarsThickness.Thin, "Тонкие"),
            (BarsThickness.Normal, "Обычные"),
            (BarsThickness.Thick, "Толстые"));

    private Entry SensitivityGroup(BarsSensitivity current) =>
        Group("Чувствительность", current, (s, v) => s with { BarsSensitivity = v },
            (BarsSensitivity.Low, "Спокойнее"),
            (BarsSensitivity.Normal, "Обычная"),
            (BarsSensitivity.High, "Сильнее"));

    private Entry PlacementGroup(BarsPlacement current) =>
        Group("Место", current, (s, v) => s with { BarsPlacement = v },
            (BarsPlacement.NearTray, "У трея"),
            (BarsPlacement.NextToWidget, "Рядом с виджетом"),
            (BarsPlacement.Hidden, "Не показывать"));

    // Задержали курсор на стиле: рядом живой блок в этом стиле.
    /// <summary>Стили визуализатора по порядку, с названиями для меню и галереи.</summary>
    public static readonly IReadOnlyList<(BarsMode Mode, string Text)> BarsStyles =
    [
        (BarsMode.Bars, "Столбики от середины"),
        (BarsMode.BarsBottom, "Эквалайзер"),
        (BarsMode.Spectrum, "Спектр"),
        (BarsMode.Wave, "Волна"),
        (BarsMode.Led, "Сегменты LED"),
        (BarsMode.Scope, "Осциллограф"),
        (BarsMode.Glow, "Огни"),
        (BarsMode.Sparks, "Искры"),
    ];

    private Entry StyleGroup(BarsMode current)
    {
        return new Entry("Стиль", Choice: true, Children: BarsStyles
            .Select(s => new Entry(s.Text, current == s.Mode, () => settings.Update(x => x with { BarsMode = s.Mode }), Preview: () => barsPreview(s.Mode)))
            .ToList());
    }

    // Тема и настройки обеих: настраивать можно любую, даже пока выбрана другая, и они не сбрасывают друг друга.
    private Entry ThemeGroup(AppSettings current) => new("Оформление", Children:
    [
        new Entry("Стеклянная тема", current.GlassWidgets, () => settings.Update(s => s with { GlassWidgets = true })),
        new Entry("Стандартная тема", !current.GlassWidgets, () => settings.Update(s => s with { GlassWidgets = false })),
        Entry.Separator,
        new Entry("Настроить стеклянную", Children: GlassEntries(current)),
        new Entry("Настроить стандартную", Children: StandardEntries(current)),
    ]);

    private IReadOnlyList<SettingsEntry> GlassBlockEntries(AppSettings current) =>
    [
        TintGroup(current.GlassTint, (s, v) => s with { GlassTint = v }),
        Group("Толщина стекла", current.GlassFill, (s, v) => s with { GlassFill = v },
            (FillLevel.Light, "Тонкое"),
            (FillLevel.Medium, "Среднее"),
            (FillLevel.Strong, "Толстое")),
        CornersGroup(current.GlassCorners, (s, v) => s with { GlassCorners = v }),
        Toggle("Блик", current.GlassSheen, s => s with { GlassSheen = !s.GlassSheen }),
        Toggle("Светлый контур", current.GlassEdge, s => s with { GlassEdge = !s.GlassEdge }),
        Toggle("Цвет перетекает, пока играет музыка", current.GlassMotion, s => s with { GlassMotion = !s.GlassMotion }),
    ];

    // Меню по правому щелчку: всё про стекло одним списком.
    private IReadOnlyList<SettingsEntry> GlassEntries(AppSettings current) => [.. GlassBlockEntries(current), GlassPageEntry(current)];

    private Entry GlassPageEntry(AppSettings current) =>
        Toggle("Стекло в окне программы", current.GlassPage, s => s with { GlassPage = !s.GlassPage });

    private IReadOnlyList<SettingsEntry> StandardEntries(AppSettings current) =>
    [
        TintGroup(current.StandardTint, (s, v) => s with { StandardTint = v }),
        FillGroup("Заметность блока", current.StandardFill, (s, v) => s with { StandardFill = v }),
        CornersGroup(current.StandardCorners, (s, v) => s with { StandardCorners = v }),
    ];

    private Entry TintGroup(TintLevel current, Func<AppSettings, TintLevel, AppSettings> set) =>
        Group("Оттенок обложки", current, set,
            (TintLevel.Off, "Выключен"),
            (TintLevel.Weak, "Слабый"),
            (TintLevel.Medium, "Средний"),
            (TintLevel.Strong, "Сильный"));

    private Entry FillGroup(string title, FillLevel current, Func<AppSettings, FillLevel, AppSettings> set) =>
        Group(title, current, set,
            (FillLevel.Light, "Лёгкая"),
            (FillLevel.Medium, "Средняя"),
            (FillLevel.Strong, "Плотная"));

    private Entry CornersGroup(CornerStyle current, Func<AppSettings, CornerStyle, AppSettings> set) =>
        Group("Углы", current, set,
            (CornerStyle.Small, "Малое скругление"),
            (CornerStyle.Medium, "Среднее скругление"),
            (CornerStyle.Capsule, "Капсула"));

    // «Свои цвета…» не просто выбирает палитру, а открывает окно выбора цветов.
    private Entry ColorGroup(BarsPalette current)
    {
        var group = Group("Цвет", current, (s, v) => s with { BarsPalette = v },
            (BarsPalette.Accent, "Цвет акцента Windows"),
            (BarsPalette.Mono, "Как текст панели"),
            (BarsPalette.Cover, "Из обложки"));
        var custom = new Entry("Свои цвета…", current == BarsPalette.Custom, editBarsColors);
        return group with { Children = [.. group.Children!, custom] };
    }

    // Галочка показывает, запустит ли Windows программу на самом деле: выключение в диспетчере задач или
    // в «Параметрах» главнее нашей настройки. Включение отсюда снимает и запрет Windows — это выбор самого человека.
    private Entry AutostartEntry(AppSettings current)
    {
        var blocked = Autostart.IsBlockedByWindows();
        return new("Запускать вместе с Windows", current.StartWithWindows && !blocked, () =>
        {
            if (current.StartWithWindows && blocked)
                Autostart.Unblock();
            else
                settings.Update(s => s with { StartWithWindows = !s.StartWithWindows });
        });
    }

    private Entry Toggle(string text, bool isChecked, Func<AppSettings, AppSettings> change) =>
        new(text, isChecked, () => settings.Update(change));

    private Entry Group<T>(string text, T current, Func<AppSettings, T, AppSettings> set, params (T Value, string Text)[] options)
        where T : struct, Enum =>
        new(text, Choice: true, Children: options
            .Select(o => new Entry(o.Text, EqualityComparer<T>.Default.Equals(current, o.Value), () => settings.Update(s => set(s, o.Value))))
            .ToList());

    private static object ToWpf(Entry entry)
    {
        if (entry.IsSeparator)
            return new Separator { Style = (Style)Application.Current.FindResource("DarkSeparator") };
        var item = new MenuItem
        {
            Header = entry.Text,
            Style = (Style)Application.Current.FindResource("DarkMenuItem"),
            IsChecked = entry.Checked == true,
            IsEnabled = entry.Enabled,
        };
        if (entry.Click is { } click)
            item.Click += (_, _) => click();
        if (entry.Preview is { } preview)
            HoverPreview.Attach(item, preview, PlacementMode.Right);
        foreach (var child in entry.Children ?? [])
            item.Items.Add(ToWpf(child));
        return item;
    }
}

/// <summary>Пункт настроек. С <c>Choice</c> — выбор одного из вариантов; с <c>Checked</c> — переключатель; иначе действие.</summary>
public sealed record SettingsEntry(string Text, bool? Checked = null, Action? Click = null, IReadOnlyList<SettingsEntry>? Children = null,
    bool Enabled = true, bool Choice = false, Func<FrameworkElement?>? Preview = null,
    string? Value = null, Action<string>? Capture = null)
{
    /// <summary>Пункт-сочетание клавиш: <c>Value</c> — текущее («» — нет), <c>Capture</c> — записать новое.</summary>
    public bool IsHotkey => Capture is not null;

    public static readonly SettingsEntry Separator = new("-");
    public bool IsSeparator => Text == "-";
}

/// <summary>
/// Раздел вкладки: рисунок-редактор над пунктами, пункты и, если раздел составной, его части — каждая своей карточкой.
/// <c>Icon</c> — ключ значка из Icons.xaml для списка разделов и заголовка.
/// </summary>
public sealed record SettingsSection(string Title, IReadOnlyList<SettingsEntry> Entries, Func<FrameworkElement>? Editor = null,
    IReadOnlyList<SettingsSection>? Parts = null, string? Icon = null)
{
    /// <summary>Пункты раздела вместе с пунктами его частей.</summary>
    public IEnumerable<SettingsEntry> AllEntries => Entries.Concat((Parts ?? []).SelectMany(p => p.AllEntries));
}

/// <summary>Таймер сна для меню: сам таймер и песня, которая играет сейчас.</summary>
public sealed record SleepControl(SleepTimer Timer, Func<string> VideoId);

/// <summary>Пункт верхней части меню трея; текст «-» — разделитель.</summary>
public sealed record TrayItem(string Text, Action? Click = null, bool Enabled = true);
