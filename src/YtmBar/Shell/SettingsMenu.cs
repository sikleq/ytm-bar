using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Меню настроек: тёмное WPF-меню у виджета, полосок, кнопки «Настройки» на сайте и у значка в трее
/// (закрывается при клике в любом месте, даже когда приложение не активно).
/// </summary>
public sealed class SettingsMenu(SettingsService settings, Action showWindow, Action exitApp, Action editBarsColors,
    Action showHistory)
{
    private sealed record Entry(string Text, bool? Checked = null, Action? Click = null, IReadOnlyList<Entry>? Children = null,
        bool Enabled = true)
    {
        public static readonly Entry Separator = new("-");
        public bool IsSeparator => Text == "-";
    }

    /// <summary>Открыть меню у курсора (виджет, полоски). Меню собирается заново, чтобы галочки были свежими.</summary>
    public void ShowAtCursor() => Open(SettingsEntries().Concat(Footer()));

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

    private static void Open(IEnumerable<Entry> entries)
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
    }

    /// <summary>Окно «История действий» (пункт меню трея).</summary>
    public void ShowHistory() => showHistory();

    private IEnumerable<Entry> SettingsEntries()
    {
        var current = settings.Current;
        yield return new Entry("Полоски", Children:
        [
            Toggle("Свёрнуто", current.BarsCollapsed, s => s with { BarsCollapsed = !s.BarsCollapsed }),
            ColorGroup(current.BarsPalette),
            Group("Вид", current.BarsMode, (s, v) => s with { BarsMode = v },
                (BarsMode.Bars, "Столбики от середины"),
                (BarsMode.BarsBottom, "Эквалайзер"),
                (BarsMode.Spectrum, "Спектр"),
                (BarsMode.Wave, "Волна"),
                (BarsMode.Dots, "Точки"),
                (BarsMode.Mirror, "Зеркальные столбики"),
                (BarsMode.Led, "Сегменты LED"),
                (BarsMode.Pixel, "Пиксели"),
                (BarsMode.Scope, "Осциллограф")),
            Group("Ширина", current.BarsWidth, (s, v) => s with { BarsWidth = v },
                (BarsWidth.Narrow, "Узкие"),
                (BarsWidth.Medium, "Средние"),
                (BarsWidth.Wide, "Широкие")),
            Toggle("Двигаться под звук", current.BarsReactToSound, s => s with { BarsReactToSound = !s.BarsReactToSound }),
            Group("Место", current.BarsPlacement, (s, v) => s with { BarsPlacement = v },
                (BarsPlacement.NearTray, "У трея"),
                (BarsPlacement.NextToWidget, "Рядом с виджетом"),
                (BarsPlacement.Hidden, "Не показывать")),
        ]);
        yield return Toggle("Блок громкости на панели", current.ShowVolumeBlock, s => s with { ShowVolumeBlock = !s.ShowVolumeBlock });
        yield return Toggle("Включать клип, а не трек", current.ShowVideo, s => s with { ShowVideo = !s.ShowVideo });
        yield return AutostartEntry(current);
    }

    // «Свои цвета…» не просто выбирает палитру, а открывает окно выбора цветов.
    private Entry ColorGroup(BarsPalette current)
    {
        var group = Group("Цвет", current, (s, v) => s with { BarsPalette = v },
            (BarsPalette.Sunset, "Закат"),
            (BarsPalette.YouTubeRed, "Красный YouTube"),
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
        new(text, Children: options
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
        foreach (var child in entry.Children ?? [])
            item.Items.Add(ToWpf(child));
        return item;
    }
}

/// <summary>Пункт верхней части меню трея; текст «-» — разделитель.</summary>
public sealed record TrayItem(string Text, Action? Click = null, bool Enabled = true);
