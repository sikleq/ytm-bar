using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>Полоски отдельным блоком на панели задач. Правый клик открывает меню настроек.</summary>
public sealed class TaskbarBars : TaskbarChildWindow
{
    private const double BlockPaddingDip = 10;

    private readonly BarsVisualizer _visualizer = new() { Height = 22, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _block;

    public TaskbarBars(Action showMenu)
    {
        Title = "YTM Bar Bars";
        Width = WidthDip(BarsWidth.Narrow);
        Height = 48;
        _block = new Border
        {
            Margin = new Thickness(0, 4, 0, 4),
            Padding = new Thickness(BlockPaddingDip, 0, BlockPaddingDip, 0),
            CornerRadius = new CornerRadius(6),
            Child = _visualizer,
        };
        Content = _block;
        MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            showMenu();
        };
    }

    /// <summary>Ширина блока вместе с отступами.</summary>
    public static double WidthDip(BarsWidth width) => width switch
    {
        BarsWidth.Medium => 104,
        BarsWidth.Wide => 164,
        _ => 64,
    };

    public bool Playing
    {
        set => _visualizer.Playing = value;
    }

    public AudioSpectrum? Audio
    {
        set => _visualizer.Audio = value;
    }

    public void ApplyLook(AppSettings settings, Color ink, Brush blockBackground)
    {
        // Почти прозрачный фон блока тоже ловит мышь: прозрачные пиксели прозрачного окна её пропускают.
        _block.Background = blockBackground;
        _visualizer.SetLook(CreateBrush(settings.BarsPalette, ink), settings.BarsMode);
    }

    private static Brush CreateBrush(BarsPalette palette, Color ink)
    {
        Brush brush = palette switch
        {
            BarsPalette.Sunset => new LinearGradientBrush(Color.FromRgb(0xFF, 0x5C, 0x93), Color.FromRgb(0xFF, 0xB3, 0x5C), 90),
            BarsPalette.YouTubeRed => new LinearGradientBrush(Color.FromRgb(0xFF, 0x00, 0x33), Color.FromRgb(0xFF, 0x6B, 0x6B), 90),
            BarsPalette.Accent => Accent(),
            _ => new SolidColorBrush(ink),
        };
        brush.Freeze();
        return brush;
    }

    private static Brush Accent()
    {
        var accent = SystemTheme.AccentColor();
        var light = Color.FromRgb(
            (byte)(accent.R + (255 - accent.R) / 2),
            (byte)(accent.G + (255 - accent.G) / 2),
            (byte)(accent.B + (255 - accent.B) / 2));
        return new LinearGradientBrush(light, accent, 90);
    }
}
