using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using YtmBar.Core;
using Forms = System.Windows.Forms;

namespace YtmBar.Shell;

/// <summary>
/// Окно «Свои цвета» полосок: 1–6 цветов, слева направо. Клик по образцу открывает выбор цвета Windows,
/// «+» добавляет цвет, правый клик по образцу убирает его. «Готово» включает палитру «Свои цвета».
/// </summary>
public sealed class BarsColorsWindow : Window
{
    private const int MaxColors = CoverColors.MaxColors;
    private const double SwatchDip = 40;
    private static BarsColorsWindow? _open;

    private readonly SettingsService _settings;
    private readonly List<Rgb> _colors;
    private readonly WrapPanel _swatches = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Border _preview = new() { Height = 22, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 0, 14) };

    private BarsColorsWindow(SettingsService settings)
    {
        _settings = settings;
        _colors = CoverColors.Parse(settings.Current.BarsCustomColors).Take(MaxColors).ToList();
        if (_colors.Count == 0)
            _colors.Add(new Rgb(0xFF, 0x5C, 0x93));

        Title = "Цвета полосок";
        Icon = AppIcon.Image();
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = (Brush)FindResource("MenuSurface");
        Foreground = (Brush)FindResource("MenuText");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        SourceInitialized += (_, _) => WindowChrome.ApplyDark(this);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                Close();
        };

        var save = DialogButton("Готово", Save);
        save.IsDefault = true;
        Content = new StackPanel
        {
            Margin = new Thickness(18),
            Width = 360,
            Children =
            {
                _preview,
                _swatches,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 18, 0, 0),
                    Children = { DialogButton("Отмена", Close), save },
                },
            },
        };
        Rebuild();
    }

    /// <summary>Открыть окно (или поднять уже открытое).</summary>
    public static void Edit(SettingsService settings)
    {
        if (_open is { } window)
        {
            window.Activate();
            return;
        }
        _open = new BarsColorsWindow(settings);
        _open.Closed += (_, _) => _open = null;
        _open.Show();
        _open.Activate();
    }

    private void Rebuild()
    {
        _preview.Background = _colors.Count == 1
            ? new SolidColorBrush(ToColor(_colors[0]))
            : new LinearGradientBrush(new GradientStopCollection(
                _colors.Select((c, i) => new GradientStop(ToColor(c), (double)i / (_colors.Count - 1)))), 0);
        _swatches.Children.Clear();
        for (var i = 0; i < _colors.Count; i++)
            _swatches.Children.Add(Swatch(i));
        if (_colors.Count < MaxColors)
            _swatches.Children.Add(AddButton());
    }

    private Border Swatch(int index)
    {
        var swatch = new Border
        {
            Width = SwatchDip,
            Height = SwatchDip,
            Margin = new Thickness(5),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = (Brush)FindResource("MenuEdge"),
            Background = new SolidColorBrush(ToColor(_colors[index])),
            Cursor = Cursors.Hand,
            ToolTip = _colors.Count > 1 ? "Сменить цвет; правый клик — убрать" : "Сменить цвет",
        };
        swatch.MouseLeftButtonUp += (_, _) => PickColor(index);
        swatch.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (_colors.Count <= 1)
                return;
            _colors.RemoveAt(index);
            Rebuild();
        };
        return swatch;
    }

    private Border AddButton()
    {
        var add = new Border
        {
            Width = SwatchDip,
            Height = SwatchDip,
            Margin = new Thickness(5),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = (Brush)FindResource("MenuEdge"),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = "Добавить цвет",
            Child = new TextBlock
            {
                Text = "+",
                FontSize = 22,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        add.MouseLeftButtonUp += (_, _) =>
        {
            _colors.Add(_colors[^1]);
            Rebuild();
            PickColor(_colors.Count - 1);
        };
        return add;
    }

    private void PickColor(int index)
    {
        var current = _colors[index];
        using var dialog = new Forms.ColorDialog
        {
            FullOpen = true,
            AnyColor = true,
            Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B),
        };
        if (dialog.ShowDialog() != Forms.DialogResult.OK)
            return;
        _colors[index] = new Rgb(dialog.Color.R, dialog.Color.G, dialog.Color.B);
        Rebuild();
    }

    private void Save()
    {
        var colors = CoverColors.Format(_colors);
        _settings.Update(s => s with { BarsPalette = BarsPalette.Custom, BarsCustomColors = colors });
        Close();
    }

    private Button DialogButton(string text, Action click)
    {
        var button = new Button
        {
            Content = text,
            Margin = new Thickness(8, 0, 0, 0),
            Style = (Style)FindResource("DarkButton"),
        };
        button.Click += (_, _) => click();
        return button;
    }

    private static Color ToColor(Rgb c) => Color.FromRgb(c.R, c.G, c.B);
}
