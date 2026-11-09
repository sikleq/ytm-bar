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
        var stage = ButtonLayoutEditor.Stage(shown ?? new Border());
        stage.Padding = new Thickness(stage.Padding.Left, CornerBand, stage.Padding.Right, stage.Padding.Bottom);
        Content = new StackPanel
        {
            Children =
            {
                new Grid { Children = { stage, CollapseButton(settings) } },
                Caption("Стиль"),
                gallery,
            },
        };
    }

    private const double StageScale = 1.5;
    private const double CornerBand = 46;

    // «Уменьшить» — маленькая кнопка в углу рисунка, а не строка во всю ширину (просьба владельца 09.11.2026).
    // Нажата — блок свёрнут в значок; кнопка тогда подсвечена.
    private Button CollapseButton(SettingsService settings)
    {
        var collapsed = settings.Current.BarsCollapsed;
        var glyph = new System.Windows.Shapes.Path { Data = (Geometry)FindResource(collapsed ? "Icon.OpenInFull" : "Icon.CloseFullscreen") };
        glyph.SetBinding(System.Windows.Shapes.Shape.FillProperty, new System.Windows.Data.Binding(nameof(Foreground))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1),
        });
        var text = collapsed ? "Вернуть размер" : "Уменьшить";
        var button = new Button
        {
            Style = (Style)FindResource("StageButton"),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 10, 10, 0),
            ToolTip = collapsed ? "Сейчас визуализатор свёрнут в значок" : "Свернуть визуализатор на панели в маленький значок",
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new Viewbox { Width = 14, Height = 14, Child = new Canvas { Width = 960, Height = 960, Children = { glyph } } },
                    new TextBlock { Text = text, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center },
                },
            },
        };
        if (collapsed)
            button.Foreground = (Brush)FindResource("MenuAccent");
        System.Windows.Automation.AutomationProperties.SetName(button, text);
        button.Click += (_, _) => Dispatcher.BeginInvoke(() => settings.Update(s => s with { BarsCollapsed = !s.BarsCollapsed }));
        return button;
    }

    private TextBlock Caption(string text) => new()
    {
        Text = text,
        FontSize = UiScale.Body,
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
            CornerRadius = UiScale.Card,
            BorderThickness = new Thickness(selected ? 2 : 1),
            BorderBrush = (Brush)FindResource(selected ? "MenuAccent" : "SettingsCardRim"),
            Background = Rest(selected),
            Cursor = Cursors.Hand,
            Child = new StackPanel
            {
                Children =
                {
                    live ?? new Border { Height = 44 },
                    new TextBlock
                    {
                        Text = text,
                        FontSize = UiScale.Body,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 8, 0, 0),
                        Foreground = (Brush)FindResource(selected ? "MenuText" : "MenuTextSubtle"),
                    },
                },
            },
        };
        System.Windows.Automation.AutomationProperties.SetName(tile, text);
        tile.MouseEnter += (_, _) => tile.Background = TileHover;
        tile.MouseLeave += (_, _) => tile.Background = Rest(selected);
        tile.MouseLeftButtonUp += (_, _) =>
        {
            if (!selected)
                Dispatcher.BeginInvoke(() => settings.Update(s => s with { BarsMode = mode }));
        };
        return tile;
    }

    // Плитки в цвет карточек вкладки; выбранная чуть подсвечена фиолетовым.
    private Brush Rest(bool selected) => selected ? TileSelected : (Brush)FindResource("SettingsCardFill");

    private static readonly Brush TileSelected = ButtonLayoutEditor.Frozen(Color.FromArgb(0x2E, 0x8B, 0x8C, 0xF8));
    private static readonly Brush TileHover = ButtonLayoutEditor.Frozen(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF));
}
