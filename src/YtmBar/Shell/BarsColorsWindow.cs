using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using YtmBar.Core;
using Forms = System.Windows.Forms;

namespace YtmBar.Shell;

/// <summary>
/// Окно «Свои цвета» визуализатора: 1–6 цветов слева направо. Щелчок по образцу открывает выбор цвета Windows, перетаскивание меняет
/// порядок, «+» добавляет цвет, правый клик убирает. Ручки на полосе задают длину каждого цвета. «Готово» включает палитру «Свои цвета».
/// Ниже до 5 сохранённых наборов: щелчок загружает, правый щелчок удаляет, щелчок по пустому месту сохраняет текущие цвета.
/// </summary>
public sealed class BarsColorsWindow : Window
{
    private const int MaxColors = CoverColors.MaxColors;
    private const double SwatchDip = 40;
    private const double SwatchMarginDip = 5;
    private const double SwatchDragDip = 5;
    private const double ContentWidthDip = 360;
    private const double HandleWidthDip = 14;
    private const double HandleHeightDip = 30;
    private const double ProfileWidthDip = 56;
    private const double ProfileHeightDip = 24;
    private static readonly Brush ActiveEdge = new SolidColorBrush(PopupInk.Accent(light: false));
    private static BarsColorsWindow? _open;

    private readonly SettingsService _settings;
    private ColorSpread _spread;
    private readonly WrapPanel _swatches = new() { Margin = new Thickness(-SwatchMarginDip, 0, -SwatchMarginDip, 0) };
    private readonly WrapPanel _profiles = new();
    private readonly Border _preview = new() { Height = 22, CornerRadius = new CornerRadius(6), VerticalAlignment = VerticalAlignment.Center };
    private readonly Canvas _handles = new() { Width = ContentWidthDip, Height = HandleHeightDip };
    private int? _pressedSwatch;
    private Point _pressedAt;
    private bool _draggingSwatch;

    private BarsColorsWindow(SettingsService settings)
    {
        _settings = settings;
        _spread = ColorSpread.Parse(settings.Current.BarsCustomColors);
        if (_spread.Colors.Count == 0)
            _spread = ColorSpread.Even([new Rgb(0xFF, 0x5C, 0x93)]);

        Title = "Цвета визуализатора";
        Icon = AppIcon.Image();
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = (Brush)FindResource("MenuSurface");
        Foreground = (Brush)FindResource("MenuText");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        QuickTips.Attach(this);
        SourceInitialized += (_, _) => WindowChrome.ApplyDark(this);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                Close();
        };
        // Захват у всей панели: при смене порядка образцы создаются заново, и захват у самого образца пропал бы.
        _swatches.MouseMove += OnSwatchesMouseMove;
        _swatches.MouseLeftButtonUp += OnSwatchesMouseUp;

        var save = DialogButton("Готово", Save);
        save.IsDefault = true;
        // Главная кнопка залита фиолетовым; наведение и нажатие — его же оттенками.
        save.Foreground = Brushes.White;
        save.Resources["ButtonFill"] = new SolidColorBrush(Color.FromRgb(0x5B, 0x5B, 0xD6));
        save.Resources["ButtonHover"] = new SolidColorBrush(Color.FromRgb(0x66, 0x66, 0xDE));
        save.Resources["ButtonPressed"] = new SolidColorBrush(Color.FromRgb(0x4B, 0x4B, 0xC0));
        var profilesTitle = new TextBlock { Text = "Профили", Margin = new Thickness(0, 6, 8, 0), Foreground = (Brush)FindResource("MenuTextSubtle") };
        DockPanel.SetDock(profilesTitle, Dock.Left);
        Content = new StackPanel
        {
            Margin = new Thickness(18),
            Width = ContentWidthDip,
            Children =
            {
                new Grid { Margin = new Thickness(0, 0, 0, 10), Children = { _preview, _handles } },
                _swatches,
                new DockPanel { Margin = new Thickness(0, 12, 0, 0), Children = { profilesTitle, _profiles } },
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
        BuildHandles();
        PaintBar();
        _swatches.Children.Clear();
        for (var i = 0; i < _spread.Colors.Count; i++)
            _swatches.Children.Add(Swatch(i));
        if (_spread.Colors.Count < MaxColors)
            _swatches.Children.Add(AddButton());
        RebuildProfiles();
    }

    private void PaintBar()
    {
        _preview.Background = Gradient(_spread);
        var boundaries = _spread.Boundaries();
        for (var i = 0; i < _handles.Children.Count; i++)
            Canvas.SetLeft(_handles.Children[i], boundaries[i] / 100.0 * ContentWidthDip - HandleWidthDip / 2);
    }

    // Ручка между соседними цветами. Сама полоска тонкая, но ловит мышь шире.
    private void BuildHandles()
    {
        _handles.Children.Clear();
        for (var i = 0; i + 1 < _spread.Colors.Count; i++)
        {
            var boundary = i;
            var handle = new Border
            {
                Width = HandleWidthDip,
                Height = HandleHeightDip,
                Background = Brushes.Transparent,
                Cursor = Cursors.SizeWE,
                ToolTip = "Потяните, чтобы изменить длину цветов",
                Child = new Border
                {
                    Width = 5,
                    Height = HandleHeightDip,
                    CornerRadius = new CornerRadius(2.5),
                    Background = Brushes.White,
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)),
                    BorderThickness = new Thickness(1),
                },
            };
            handle.MouseLeftButtonDown += (_, e) =>
            {
                handle.CaptureMouse();
                e.Handled = true;
            };
            handle.MouseMove += (_, e) =>
            {
                if (!handle.IsMouseCaptured)
                    return;
                var percent = (int)Math.Round(e.GetPosition(_handles).X / ContentWidthDip * 100);
                _spread = _spread.WithBoundary(boundary, percent);
                PaintBar();
            };
            handle.MouseLeftButtonUp += (_, _) =>
            {
                handle.ReleaseMouseCapture();
                RebuildProfiles();
            };
            _handles.Children.Add(handle);
        }
    }

    private void RebuildProfiles()
    {
        _profiles.Children.Clear();
        var saved = ColorProfiles.Parse(_settings.Current.BarsColorProfiles);
        for (var i = 0; i < saved.Count; i++)
            _profiles.Children.Add(Profile(i, saved[i]));
        if (saved.Count < ColorProfiles.Max)
            _profiles.Children.Add(SaveProfileButton());
    }

    private Border Profile(int index, string saved)
    {
        var profile = ColorSpread.Parse(saved);
        var current = profile.Format() == _spread.Format();
        var slot = new Border
        {
            Width = ProfileWidthDip,
            Height = ProfileHeightDip,
            Margin = new Thickness(4),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(current ? 2 : 1),
            BorderBrush = current ? ActiveEdge : (Brush)FindResource("MenuEdge"),
            Background = Gradient(profile),
            Cursor = Cursors.Hand,
            ToolTip = "Загрузить; правый клик — удалить",
        };
        slot.MouseLeftButtonUp += (_, _) =>
        {
            _spread = profile;
            Rebuild();
        };
        slot.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            _settings.SaveQuietly(s => s with { BarsColorProfiles = ColorProfiles.Remove(s.BarsColorProfiles, index) });
            RebuildProfiles();
        };
        return slot;
    }

    private Border SaveProfileButton()
    {
        var save = new Border
        {
            Width = ProfileWidthDip,
            Height = ProfileHeightDip,
            Margin = new Thickness(4),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            BorderBrush = (Brush)FindResource("MenuEdge"),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = "Сохранить текущие цвета как профиль",
            Child = new TextBlock { Text = "+", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        save.MouseLeftButtonUp += (_, _) =>
        {
            var colors = _spread.Format();
            _settings.SaveQuietly(s => s with { BarsColorProfiles = ColorProfiles.Add(s.BarsColorProfiles, colors) });
            RebuildProfiles();
        };
        return save;
    }

    private static Brush Gradient(ColorSpread spread) => new LinearGradientBrush(
        new GradientStopCollection(spread.Stops().Select(s => new GradientStop(ToColor(s.Color), s.Offset))), 0);

    private Border Swatch(int index)
    {
        var swatch = new Border
        {
            Width = SwatchDip,
            Height = SwatchDip,
            Margin = new Thickness(SwatchMarginDip),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = (Brush)FindResource("MenuEdge"),
            Background = new SolidColorBrush(ToColor(_spread.Colors[index])),
            Cursor = Cursors.Hand,
            Opacity = _draggingSwatch && index == _pressedSwatch ? 0.6 : 1,
            ToolTip = _spread.Colors.Count > 1
                ? "Сменить цвет; перетащите, чтобы поменять порядок; правый клик — убрать"
                : "Сменить цвет",
        };
        swatch.MouseLeftButtonDown += (_, e) =>
        {
            _pressedSwatch = index;
            _pressedAt = e.GetPosition(_swatches);
            _swatches.CaptureMouse();
            e.Handled = true;
        };
        swatch.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (_spread.Colors.Count <= 1)
                return;
            _spread = _spread.WithoutColor(index);
            Rebuild();
        };
        return swatch;
    }

    // Образец едет за курсором сразу: порядок меняется, как только курсор вошёл в соседнюю ячейку.
    private void OnSwatchesMouseMove(object sender, MouseEventArgs e)
    {
        if (_pressedSwatch is not { } from || !_swatches.IsMouseCaptured)
            return;
        var at = e.GetPosition(_swatches);
        if (!_draggingSwatch && Math.Abs(at.X - _pressedAt.X) < SwatchDragDip)
            return;
        _draggingSwatch = true;
        var cell = SwatchDip + 2 * SwatchMarginDip;
        var to = Math.Clamp((int)(at.X / cell), 0, _spread.Colors.Count - 1);
        _pressedSwatch = to;
        _spread = _spread.MoveColor(from, to);
        Rebuild();
    }

    private void OnSwatchesMouseUp(object sender, MouseButtonEventArgs e)
    {
        var pressed = _pressedSwatch;
        var dragged = _draggingSwatch;
        _pressedSwatch = null;
        _draggingSwatch = false;
        _swatches.ReleaseMouseCapture();
        if (pressed is not { } index)
            return;
        if (dragged)
            Rebuild();
        else
            PickColor(index);
    }

    private Border AddButton()
    {
        var add = new Border
        {
            Width = SwatchDip,
            Height = SwatchDip,
            Margin = new Thickness(SwatchMarginDip),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = (Brush)FindResource("MenuEdge"),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = "Добавить цвет",
            Child = new TextBlock
            {
                Text = "+",
                FontSize = UiScale.Title,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        add.MouseLeftButtonUp += (_, _) =>
        {
            _spread = _spread.WithColor(_spread.Colors[^1]);
            Rebuild();
            PickColor(_spread.Colors.Count - 1);
        };
        return add;
    }

    private void PickColor(int index)
    {
        var current = _spread.Colors[index];
        using var dialog = new Forms.ColorDialog
        {
            FullOpen = true,
            AnyColor = true,
            Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B),
        };
        if (dialog.ShowDialog() != Forms.DialogResult.OK)
            return;
        _spread = _spread.WithColorAt(index, new Rgb(dialog.Color.R, dialog.Color.G, dialog.Color.B));
        Rebuild();
    }

    private void Save()
    {
        var colors = _spread.Format();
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
