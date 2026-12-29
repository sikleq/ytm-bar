using System.Windows;
using System.Windows.Media;

namespace YtmBar.Shell;

/// <summary>
/// Общие цвета всего, что всплывает над панелью задач: плеер, громкость, карточка песни, история и меню — в тёмной и светлой
/// теме панели (макеты 29.12.2026). Кисти кладутся в ресурсы окна или меню; стили берут их через DynamicResource.
/// Ключи <c>Menu*</c> на уровне программы остаются тёмными: вкладка настроек тёмная всегда.
/// </summary>
public static class PopupInk
{
    /// <summary>Единственный цвет включённого: фиолетовый с неба иконки программы, на светлом — темнее.</summary>
    public static Color Accent(bool light) => light ? Color.FromRgb(0x4F, 0x46, 0xE5) : Color.FromRgb(0x8B, 0x8C, 0xF8);

    public static Color Ink(bool light) => light ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White;

    public static Color Subtle(bool light) => light ? Color.FromRgb(0x5C, 0x5C, 0x5C) : Color.FromRgb(0xA8, 0xA8, 0xA8);

    public static Color Surface(bool light) => light ? Color.FromArgb(0xF2, 0xF3, 0xF3, 0xF3) : Color.FromArgb(0xF2, 0x1C, 0x1C, 0x1C);

    public static Color Raised(bool light) => light ? Color.FromRgb(0xE4, 0xE4, 0xE4) : Color.FromRgb(0x2B, 0x2B, 0x2B);

    public static void Fill(ResourceDictionary r, bool light)
    {
        var ink = Ink(light);
        SolidColorBrush Tint(byte alpha) => Solid(Color.FromArgb(alpha, ink.R, ink.G, ink.B));
        var fg = Solid(ink);
        var subtle = Solid(Subtle(light));
        var surface = Solid(Surface(light));
        var edge = Tint(0x26);
        var hover = Tint(0x1F);
        var accent = Solid(Accent(light));
        r["Fg"] = fg;
        r["FgSubtle"] = subtle;
        r["Block"] = Tint(0x14);
        r["BlockHover"] = hover;
        r["Hover"] = hover;
        r["Pressed"] = Tint(0x12);
        r["Track"] = Tint(0x33);
        r["Edge"] = edge;
        r["OnAccent"] = Solid(light ? Colors.White : Color.FromRgb(0x14, 0x14, 0x14));
        r["Surface"] = surface;
        r["Active"] = accent;

        r["MenuSurface"] = surface;
        r["MenuEdge"] = edge;
        r["MenuText"] = fg;
        r["MenuTextSubtle"] = subtle;
        r["MenuHover"] = hover;
        r["MenuAccent"] = accent;
        r["ScrollThumb"] = Tint(0x66);
        r["ButtonFill"] = Solid(Raised(light));
        r["ButtonEdge"] = Brushes.Transparent;
        r["ButtonHover"] = Tint(0x33);
        r["ButtonPressed"] = Tint(0x12);
    }

    private static SolidColorBrush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
