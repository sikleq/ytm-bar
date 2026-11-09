using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Раздел «Визуализатор» во вкладке настроек: все стили живыми плитками, с тем же звуком, цветом, шириной и толщиной,
/// что на панели. Щелчок по плитке выбирает стиль. Ниже — обычные пункты раздела (цвет, ширина, тонкая настройка).
/// </summary>
public sealed class BarsEditor : UserControl
{
    private const double TileWidth = 196;

    public BarsEditor(SettingsService settings, Func<BarsMode, FrameworkElement?> preview)
    {
        var current = settings.Current.BarsMode;
        var gallery = new WrapPanel { Margin = new Thickness(0, 0, 0, 10), HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var (mode, text) in SettingsMenu.BarsStyles)
            gallery.Children.Add(Tile(mode, text, mode == current, preview, settings));
        // Сверху — блок таким, какой он сейчас на панели (тот же стиль, цвет, ширина и звук), крупнее в полтора раза.
        var shown = preview(current);
        if (shown is not null)
        {
            shown.IsHitTestVisible = false;
            shown.LayoutTransform = new ScaleTransform(StageScale, StageScale);
        }
        Content = new StackPanel
        {
            Children =
            {
                ButtonLayoutEditor.Stage(shown ?? new Border()),
                Caption("Стиль"),
                gallery,
            },
        };
    }

    private const double StageScale = 1.5;

    private TextBlock Caption(string text) => new()
    {
        Text = text,
        FontSize = 14,
        Foreground = (Brush)FindResource("MenuTextSubtle"),
        Margin = new Thickness(2, 4, 0, 8),
    };

    private FrameworkElement Tile(BarsMode mode, string text, bool selected, Func<BarsMode, FrameworkElement?> preview, SettingsService settings)
    {
        var live = preview(mode);
        if (live is not null)
        {
            live.HorizontalAlignment = HorizontalAlignment.Center;
            live.IsHitTestVisible = false;
        }
        var tile = new Border
        {
            Width = TileWidth,
            Margin = new Thickness(0, 0, 10, 10),
            Padding = new Thickness(8, 10, 8, 8),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(selected ? 2 : 1),
            BorderBrush = (Brush)FindResource(selected ? "MenuAccent" : "MenuEdge"),
            Background = (Brush)FindResource("MenuSurface"),
            Cursor = Cursors.Hand,
            Child = new StackPanel
            {
                Children =
                {
                    live ?? new Border { Height = 44 },
                    new TextBlock
                    {
                        Text = text,
                        FontSize = 13,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 8, 0, 0),
                        Foreground = (Brush)FindResource(selected ? "MenuText" : "MenuTextSubtle"),
                    },
                },
            },
        };
        System.Windows.Automation.AutomationProperties.SetName(tile, text);
        tile.MouseEnter += (_, _) => tile.Background = (Brush)FindResource("MenuHover");
        tile.MouseLeave += (_, _) => tile.Background = (Brush)FindResource("MenuSurface");
        tile.MouseLeftButtonUp += (_, _) =>
        {
            if (!selected)
                Dispatcher.BeginInvoke(() => settings.Update(s => s with { BarsMode = mode }));
        };
        return tile;
    }
}
