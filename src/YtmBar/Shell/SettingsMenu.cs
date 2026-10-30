using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using YtmBar.Core;
using Forms = System.Windows.Forms;

namespace YtmBar.Shell;

/// <summary>
/// Меню настроек. Одно описание пунктов, два вида: тёмное WPF-меню у виджета и полосок
/// (закрывается при клике в любом месте, даже когда приложение не активно) и подменю «Настройки» в трее (WinForms).
/// </summary>
public sealed class SettingsMenu(SettingsService settings, Action showWindow, Action exitApp)
{
    private sealed record Entry(string Text, bool? Checked = null, Action? Click = null, IReadOnlyList<Entry>? Children = null)
    {
        public static readonly Entry Separator = new("-");
        public bool IsSeparator => Text == "-";
    }

    /// <summary>Открыть меню у курсора (виджет, полоски). Меню собирается заново, чтобы галочки были свежими.</summary>
    public void ShowAtCursor()
    {
        var menu = new ContextMenu
        {
            Style = (Style)Application.Current.FindResource("DarkContextMenu"),
            Placement = PlacementMode.MousePoint,
            StaysOpen = false,
        };
        var entries = SettingsEntries().Append(Entry.Separator)
            .Append(new Entry("Открыть YTM Bar", Click: showWindow))
            .Append(new Entry("Выход", Click: exitApp));
        foreach (var entry in entries)
            menu.Items.Add(ToWpf(entry));
        menu.IsOpen = true;
    }

    /// <summary>Пункты настроек в подменю трея.</summary>
    public void Fill(Forms.ToolStripItemCollection items)
    {
        foreach (var entry in SettingsEntries())
            items.Add(ToForms(entry));
    }

    private IEnumerable<Entry> SettingsEntries()
    {
        var current = settings.Current;
        yield return new Entry("Полоски", Children:
        [
            Group("Цвет", current.BarsPalette, (s, v) => s with { BarsPalette = v },
                (BarsPalette.Sunset, "Закат"),
                (BarsPalette.YouTubeRed, "Красный YouTube"),
                (BarsPalette.Accent, "Цвет акцента Windows"),
                (BarsPalette.Mono, "Как текст панели")),
            Group("Вид", current.BarsMode, (s, v) => s with { BarsMode = v },
                (BarsMode.Bars, "Столбики от середины"),
                (BarsMode.BarsBottom, "Эквалайзер"),
                (BarsMode.Spectrum, "Спектр"),
                (BarsMode.Wave, "Волна"),
                (BarsMode.Dots, "Точки")),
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
        yield return Toggle("Запускать вместе с Windows", current.StartWithWindows, s => s with { StartWithWindows = !s.StartWithWindows });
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
        };
        if (entry.Click is { } click)
            item.Click += (_, _) => click();
        foreach (var child in entry.Children ?? [])
            item.Items.Add(ToWpf(child));
        return item;
    }

    private static Forms.ToolStripItem ToForms(Entry entry)
    {
        if (entry.IsSeparator)
            return new Forms.ToolStripSeparator();
        var item = new Forms.ToolStripMenuItem(entry.Text) { Checked = entry.Checked == true };
        if (entry.Click is { } click)
            item.Click += (_, _) => click();
        foreach (var child in entry.Children ?? [])
            item.DropDownItems.Add(ToForms(child));
        return item;
    }
}
