using System.Windows.Forms;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>Меню настроек: по правому клику на виджете и полосках, и подменю «Настройки» в трее.</summary>
public sealed class SettingsMenu(SettingsService settings, Action showWindow, Action exitApp)
{
    /// <summary>Открыть меню у курсора (виджет, полоски). Меню собирается заново, чтобы галочки были свежими.</summary>
    public void ShowAtCursor()
    {
        var menu = new ContextMenuStrip();
        Fill(menu.Items);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Открыть YTM Bar", null, (_, _) => showWindow()));
        menu.Items.Add(new ToolStripMenuItem("Выход", null, (_, _) => exitApp()));
        menu.Closed += (_, _) => menu.BeginInvoke(menu.Dispose);
        menu.Show(Cursor.Position);
    }

    public void Fill(ToolStripItemCollection items)
    {
        var current = settings.Current;

        var bars = new ToolStripMenuItem("Полоски");
        bars.DropDownItems.Add(Group("Цвет", current.BarsPalette, (s, v) => s with { BarsPalette = v },
            (BarsPalette.Sunset, "Закат"),
            (BarsPalette.YouTubeRed, "Красный YouTube"),
            (BarsPalette.Accent, "Цвет акцента Windows"),
            (BarsPalette.Mono, "Как текст панели")));
        bars.DropDownItems.Add(Group("Вид", current.BarsMode, (s, v) => s with { BarsMode = v },
            (BarsMode.Bars, "Столбики от середины"),
            (BarsMode.BarsBottom, "Эквалайзер"),
            (BarsMode.Spectrum, "Спектр"),
            (BarsMode.Wave, "Волна"),
            (BarsMode.Dots, "Точки")));
        bars.DropDownItems.Add(Group("Ширина", current.BarsWidth, (s, v) => s with { BarsWidth = v },
            (BarsWidth.Narrow, "Узкие"),
            (BarsWidth.Medium, "Средние"),
            (BarsWidth.Wide, "Широкие")));
        bars.DropDownItems.Add(Toggle("Двигаться под звук", current.BarsReactToSound,
            s => s with { BarsReactToSound = !s.BarsReactToSound }));
        bars.DropDownItems.Add(Group("Место", current.BarsPlacement, (s, v) => s with { BarsPlacement = v },
            (BarsPlacement.NearTray, "У трея"),
            (BarsPlacement.NextToWidget, "Рядом с виджетом"),
            (BarsPlacement.Hidden, "Не показывать")));
        items.Add(bars);

        items.Add(Toggle("Включать клип, а не трек", current.ShowVideo, s => s with { ShowVideo = !s.ShowVideo }));
        items.Add(Toggle("Запускать вместе с Windows", current.StartWithWindows,
            s => s with { StartWithWindows = !s.StartWithWindows }));
    }

    private ToolStripMenuItem Toggle(string text, bool isChecked, Func<AppSettings, AppSettings> change) =>
        new(text, null, (_, _) => settings.Update(change)) { Checked = isChecked };

    private ToolStripMenuItem Group<T>(string text, T current, Func<AppSettings, T, AppSettings> set,
        params (T Value, string Text)[] options) where T : struct, Enum
    {
        var group = new ToolStripMenuItem(text);
        foreach (var (value, label) in options)
        {
            var chosen = value;
            group.DropDownItems.Add(new ToolStripMenuItem(label, null, (_, _) => settings.Update(s => set(s, chosen)))
            {
                Checked = EqualityComparer<T>.Default.Equals(current, value),
            });
        }
        return group;
    }
}
