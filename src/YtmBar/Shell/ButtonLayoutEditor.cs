using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Редактор кнопок во вкладке настроек (просьба владельца 09.11.2026): нарисовано место — виджет, всплывающий плеер или окно —
/// теми же кнопками и блоками, что в настоящем, и кнопки перетаскиваются между его частями и полкой убранных.
/// Рисунки — в <see cref="ButtonLayoutDrawings"/>.
/// </summary>
public sealed class ButtonLayoutEditor : UserControl
{
    private const string DragFormat = "YtmBar.LayoutButton";
    private const string PieceFormat = "YtmBar.LayoutPiece";
    private const double DraggedOpacity = 0.35;
    private const double EmptyLaneHeight = 28;
    private static readonly Brush LaneHover = Frozen(Color.FromArgb(0x33, 0x8B, 0x8C, 0xF8));
    private static readonly Brush StageBrush = StageFill();
    private static readonly Brush StageEdge = Frozen(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));

    private readonly SettingsService _settings;
    private readonly Func<AppSettings, string, AppSettings> _write;
    private readonly IReadOnlyDictionary<string, (string Icon, string Name)> _looks;
    private readonly ButtonLayout _layout;
    private readonly Border _marker = new() { Width = 2, Height = 26, CornerRadius = new CornerRadius(1), IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center };
    private Point? _pressAt;
    private readonly IReadOnlyList<LayoutPiece> _pieces;

    /// <param name="draw">Рисует место; части с кнопками и полку убранных берёт у редактора (<see cref="Lane"/>, <see cref="Shelf"/>).</param>
    public ButtonLayoutEditor(SettingsService settings, ButtonSet set, Func<AppSettings, string> read, Func<AppSettings, string, AppSettings> write,
        IReadOnlyDictionary<string, (string Icon, string Name)> looks, Func<ButtonLayoutEditor, FrameworkElement> draw,
        IReadOnlyList<LayoutPiece>? pieces = null)
    {
        _settings = settings;
        _pieces = pieces ?? [];
        _write = write;
        _looks = looks;
        _layout = ButtonLayout.Parse(set, read(settings.Current));
        _marker.SetResourceReference(Border.BackgroundProperty, "MenuAccent");
        _reset = new Button { Content = ResetLabel(), Style = (Style)FindResource("StageButton"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(_reset, "Как было");
        // «Как было» возвращает и кнопки, и убранные части места.
        var defaults = ButtonLayout.Parse(set, set.DefaultText).Format();
        _reset.Click += (_, _) => Dispatcher.BeginInvoke(() => _settings.Update(s => _pieces.Aggregate(_write(s, defaults), (x, p) => p.Set(x, true))));
        // Возвращать нечего — кнопки нет: неактивная кнопка в углу рисунка только мешала бы.
        _reset.Visibility = _layout.Format() != defaults || _pieces.Any(p => !p.Shown) ? Visibility.Visible : Visibility.Collapsed;
        Margin = new Thickness(0, 0, 0, 16);
        Content = draw(this);
    }

    private readonly Button _reset;

    /// <summary>Сцена: рисунок по центру на тёмной подложке, как место на экране.</summary>
    public static Border Stage(FrameworkElement content)
    {
        content.HorizontalAlignment = HorizontalAlignment.Center;
        return new Border
        {
            Background = StageBrush,
            BorderBrush = StageEdge,
            BorderThickness = new Thickness(1),
            CornerRadius = UiScale.Card,
            Padding = new Thickness(20, 22, 20, 22),
            Margin = new Thickness(0, 0, 0, 14),
            Child = content,
        };
    }

    /// <summary>
    /// Сцена этого места: рисунок по центру слева, справа полка убранного с «Как было» над ней
    /// (просьба владельца 09.11.2026: полка строкой под рисунком оставляла много пустого места). Черты между ними нет:
    /// полку и так отделяет её пунктир, а черта выглядела лишней (владелец, 09.11.2026).
    /// <paramref name="shelfBackground"/> — фон самого места, чтобы кнопки на полке выглядели так же, как на рисунке.
    /// </summary>
    public Border Scene(FrameworkElement content, Func<string, FrameworkElement> face, Brush shelfBackground)
    {
        content.HorizontalAlignment = HorizontalAlignment.Center;
        content.VerticalAlignment = VerticalAlignment.Center;
        content.Margin = new Thickness(0, 0, 24, 0);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ShelfWidth) });
        grid.Children.Add(content);
        var shelf = ShelfPanel(face, shelfBackground);
        Grid.SetColumn(shelf, 1);
        grid.Children.Add(shelf);
        return new Border
        {
            Background = StageBrush,
            BorderBrush = StageEdge,
            BorderThickness = new Thickness(1),
            CornerRadius = UiScale.Card,
            Padding = new Thickness(20, 18, 18, 18),
            Child = grid,
        };
    }

    private const double ShelfWidth = 250;
    // Мягкий свет сверху посередине: рисунок стоит в пятне света, края подложки темнее.
    private static Brush StageFill()
    {
        var brush = new RadialGradientBrush(Color.FromRgb(0x1E, 0x1E, 0x2A), Color.FromRgb(0x0F, 0x0F, 0x14))
        {
            Center = new Point(0.5, 0.2),
            GradientOrigin = new Point(0.5, 0.2),
            RadiusX = 0.8,
            RadiusY = 1.1,
        };
        brush.Freeze();
        return brush;
    }

    // Полка: заголовок «Убрано» и «Как было» в одну строку, ниже пунктирная область во всю высоту сцены.
    private DockPanel ShelfPanel(Func<string, FrameworkElement> face, Brush background)
    {
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10), MinHeight = 28 };
        DockPanel.SetDock(_reset, Dock.Right);
        header.Children.Add(_reset);
        header.Children.Add(new TextBlock
        {
            Text = "Убрано",
            FontSize = UiScale.Body,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("MenuTextSubtle"),
            VerticalAlignment = VerticalAlignment.Center,
        });
        DockPanel.SetDock(header, Dock.Top);

        var shelf = Shelf(face);
        shelf.Padding = new Thickness(8);
        shelf.VerticalAlignment = VerticalAlignment.Stretch;
        if (shelf.Child is Panel row)
            row.VerticalAlignment = VerticalAlignment.Top;
        var frame = new Grid { MinHeight = 96, ClipToBounds = true };
        frame.Children.Add(new Border { Background = background, CornerRadius = UiScale.Card });
        frame.Children.Add(new Rectangle { RadiusX = 12, RadiusY = 12, StrokeThickness = 1, StrokeDashArray = [4, 3], Stroke = StageEdgeStrong, IsHitTestVisible = false });
        if (!_layout.HiddenButtons.Any() && _pieces.All(p => p.Shown))
        {
            frame.Children.Add(new TextBlock
            {
                Text = _pieces.Count > 0 ? "Перетащите сюда кнопку или блок, чтобы убрать" : "Перетащите сюда кнопку, чтобы убрать её",
                FontSize = UiScale.Small,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(24, 30, 24, 12),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)FindResource("MenuTextSubtle"),
                IsHitTestVisible = false,
            });
        }
        frame.Children.Add(shelf);
        return new DockPanel { LastChildFill = true, Children = { header, frame } };
    }
    private static readonly Brush StageEdgeStrong = Frozen(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));

    /// <summary>
    /// Часть места, которая убирается целиком (блок громкости, перемотка, фильтры микса): перетащить на полку — спрятать,
    /// с полки обратно на её место — показать. Вместо убранной на рисунке пунктир её размера.
    /// </summary>
    public FrameworkElement Piece(string id, FrameworkElement look, Size empty)
    {
        var piece = _pieces.Single(p => p.Id == id);
        if (piece.Shown)
            return Draggable(look, piece.Name, () => new DataObject(PieceFormat, id));
        var slot = new Grid
        {
            Width = double.IsNaN(empty.Width) ? double.NaN : empty.Width,
            Height = empty.Height,
            AllowDrop = true,
            Background = Brushes.Transparent,
            ToolTip = $"Сюда можно вернуть: {piece.Name}",
        };
        var mark = new Rectangle { RadiusX = 8, RadiusY = 8, StrokeThickness = 1, StrokeDashArray = [3, 3], Fill = Brushes.Transparent };
        mark.SetResourceReference(Shape.StrokeProperty, "FgSubtle");
        slot.Children.Add(mark);
        slot.DragOver += (_, e) =>
        {
            e.Handled = true;
            var fits = e.Data.GetData(PieceFormat) as string == id;
            e.Effects = fits ? DragDropEffects.Move : DragDropEffects.None;
            mark.Fill = fits ? LaneHover : Brushes.Transparent;
        };
        slot.DragLeave += (_, _) => mark.Fill = Brushes.Transparent;
        slot.Drop += (_, e) =>
        {
            mark.Fill = Brushes.Transparent;
            if (e.Data.GetData(PieceFormat) as string == id)
                SetPiece(id, true);
        };
        return slot;
    }

    // Разделитель или растяжка на полке: короткая черта или стрелки и подпись, в цветах места.
    private Border RepeatableChip(string id)
    {
        FrameworkElement mark;
        if (id == ButtonLayout.Separator)
        {
            var line = new Rectangle { Width = 1.5, Height = 14, Margin = new Thickness(7, 0, 7, 0) };
            line.SetResourceReference(Shape.FillProperty, "Fg");
            mark = line;
        }
        else
        {
            var glyph = new Path { Data = (Geometry)FindResource("Icon.ArrowRange") };
            glyph.SetResourceReference(Shape.FillProperty, "Fg");
            mark = new Viewbox { Width = 16, Height = 16, Child = new Canvas { Width = 960, Height = 960, Children = { glyph } } };
        }
        var text = new TextBlock { Text = id == ButtonLayout.Separator ? "Разделитель" : "Растяжка", FontSize = UiScale.Small, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        var chip = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(6, 5, 10, 5),
            Margin = new Thickness(3),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { mark, text } },
        };
        chip.SetResourceReference(Border.BackgroundProperty, "Hover");
        return chip;
    }

    // Убранная часть на полке: значок и название, в цветах места.
    private Border PieceChip(LayoutPiece piece)
    {
        var glyph = new Path { Data = (Geometry)FindResource(piece.Icon) };
        glyph.SetResourceReference(Shape.FillProperty, "Fg");
        var text = new TextBlock { Text = piece.Name, FontSize = UiScale.Small, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        var chip = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 5, 10, 5),
            Margin = new Thickness(4, 2, 4, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children = { new Viewbox { Width = 16, Height = 16, Child = new Canvas { Width = 960, Height = 960, Children = { glyph } } }, text },
            },
        };
        chip.SetResourceReference(Border.BackgroundProperty, "Hover");
        return chip;
    }

    private void SetPiece(string id, bool shown)
    {
        var piece = _pieces.Single(p => p.Id == id);
        Dispatcher.BeginInvoke(() => _settings.Update(s => piece.Set(s, shown)));
    }

    private StackPanel ResetLabel()
    {
        var glyph = new Path { Data = (Geometry)FindResource("Icon.RestartAlt") };
        glyph.SetBinding(Shape.FillProperty, new System.Windows.Data.Binding(nameof(Foreground)) { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1) });
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                new Viewbox { Width = 14, Height = 14, Child = new Canvas { Width = 960, Height = 960, Children = { glyph } } },
                new TextBlock { Text = "Как было", Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center },
            },
        };
    }

    internal static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public TextBlock Caption(string text) => new()
    {
        Text = text,
        FontSize = UiScale.Body,
        Foreground = (Brush)FindResource("MenuTextSubtle"),
        Margin = new Thickness(2, 4, 0, 8),
    };

    /// <summary>Имя кнопки для подсказки и экранного диктора.</summary>
    public string NameOf(string id) => id switch
    {
        ButtonLayout.Separator => "Разделитель",
        ButtonLayout.Spacer => "Растяжка: занимает свободное место ряда",
        _ => _looks[id].Name,
    };

    /// <summary>Ключ значка из <c>Icons.xaml</c> для кнопки или части.</summary>
    public string IconKeyOf(string id) => id == ButtonLayout.Spacer ? "Icon.ArrowRange" : _looks[id].Icon;

    /// <summary>Ряд плеера, в который можно бросать кнопки: сам ряд рисует <paramref name="panel"/> (как в настоящем плеере).</summary>
    public Border LaneIn(int zone, Func<string, FrameworkElement> face, Panel panel, double emptyWidth = 40) => Lane(zone, face, panel, emptyWidth);

    /// <summary>Добавить пустой ряд снизу.</summary>
    public void AddRow() => Save(_layout.AddRow());

    /// <summary>Убрать ряд; его кнопки уходят на полку.</summary>
    public void RemoveRow(int row) => Save(_layout.RemoveRow(row));

    public int RowCount => _layout.Zones.Count;

    public IReadOnlyList<string> Row(int row) => _layout.Zones[row];

    /// <summary>Значок кнопки из <c>Icons.xaml</c>.</summary>
    public object IconOf(string id) => FindResource(_looks[id].Icon);

    /// <summary>
    /// Часть места с кнопками: кнопки нарисованы через <paramref name="face"/> так же, как в настоящем месте. Сюда можно бросить
    /// кнопку, место вставки показывает розовая черта. Пустая часть видна пунктиром, иначе в неё нечего было бы бросить.
    /// </summary>
    public Border Lane(int zone, Func<string, FrameworkElement> face, double emptyWidth = 40) =>
        Lane(zone, face, new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }, emptyWidth);

    /// <summary>Полка убранных кнопок: разделитель на ней есть всегда, его можно брать сколько угодно раз.</summary>
    public Border Shelf(Func<string, FrameworkElement> face) =>
        Lane(ButtonLayout.Hidden, face, new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }, 0);

    private Border Lane(int zone, Func<string, FrameworkElement> face, Panel row, double emptyWidth)
    {
        var items = _layout.In(zone).ToList();
        if (zone == ButtonLayout.Hidden)
        {
            items.Add(ButtonLayout.Separator);
            if (_layout.Set.Rows)
                items.Add(ButtonLayout.Spacer);
        }
        for (var i = 0; i < items.Count; i++)
        {
            var (id, index) = (items[i], i);
            // На полке разделитель и растяжка — «таблетки» с подписью: одна черта без подписи выглядела лишней (владелец, 09.11.2026).
            var look = zone == ButtonLayout.Hidden && ButtonLayout.IsRepeatable(id) ? RepeatableChip(id) : face(id);
            row.Children.Add(Draggable(look, NameOf(id), () => new DataObject(DragFormat, new ChipData(id, zone, index))));
        }
        if (zone == ButtonLayout.Hidden)
        {
            foreach (var piece in _pieces.Where(p => !p.Shown))
                row.Children.Add(Draggable(PieceChip(piece), piece.Name, () => new DataObject(PieceFormat, piece.Id)));
        }
        if (items.Count == 0)
            row.Children.Add(EmptyMark(emptyWidth));
        var frame = new Border { Child = row, AllowDrop = true, Background = Brushes.Transparent, CornerRadius = UiScale.Button };
        frame.DragOver += (_, e) =>
        {
            // Часть места убирается только на полку: в ряд кнопок её не бросить.
            var piece = zone == ButtonLayout.Hidden && e.Data.GetDataPresent(PieceFormat);
            if (!e.Data.GetDataPresent(DragFormat) && !piece)
                return;
            e.Effects = DragDropEffects.Move;
            e.Handled = true;
            frame.Background = LaneHover;
            ShowMarker(row, zone == ButtonLayout.Hidden ? -1 : InsertIndex(row, e.GetPosition(row)));
        };
        frame.DragLeave += (_, _) =>
        {
            frame.Background = Brushes.Transparent;
            ShowMarker(row, -1);
        };
        frame.Drop += (_, e) =>
        {
            frame.Background = Brushes.Transparent;
            var index = InsertIndex(row, e.GetPosition(row));
            ShowMarker(row, -1);
            if (e.Data.GetData(DragFormat) is ChipData data)
                Save(_layout.Move(data.Id, data.Zone, data.Index, zone, index));
            else if (zone == ButtonLayout.Hidden && e.Data.GetData(PieceFormat) is string id)
                SetPiece(id, false);
        };
        return frame;
    }

    private Rectangle EmptyMark(double width)
    {
        var mark = new Rectangle
        {
            Width = width,
            Height = EmptyLaneHeight,
            RadiusX = 6,
            RadiusY = 6,
            StrokeThickness = 1,
            StrokeDashArray = [3, 3],
            Fill = Brushes.Transparent,
            Tag = EmptyTag,
            ToolTip = "Сюда можно перетащить кнопку",
        };
        mark.SetResourceReference(Shape.StrokeProperty, "FgSubtle");
        return mark;
    }

    private static readonly object EmptyTag = new();

    // Место вставки: перед первой кнопкой, середина которой правее курсора (в своей строке, если ряд переносится).
    private int InsertIndex(Panel row, Point at)
    {
        var index = 0;
        foreach (var child in row.Children.OfType<FrameworkElement>())
        {
            if (child == _marker || child.Tag == EmptyTag)
                continue;
            var origin = child.TranslatePoint(new Point(0, 0), row);
            var sameLine = at.Y >= origin.Y && at.Y < origin.Y + child.ActualHeight;
            if (origin.Y > at.Y || sameLine && at.X < origin.X + child.ActualWidth / 2)
                return index;
            index++;
        }
        return index;
    }

    private void ShowMarker(Panel row, int index)
    {
        if (_marker.Parent is Panel parent)
            parent.Children.Remove(_marker);
        if (index >= 0)
            row.Children.Insert(Math.Min(index, row.Children.Count), _marker);
    }

    // Кнопка на рисунке не нажимается: щелчок по ней начинает перетаскивание. Подсветка при наведении остаётся как в настоящей.
    private FrameworkElement Draggable(FrameworkElement element, string name, Func<DataObject> data)
    {
        element.Cursor = Cursors.SizeAll;
        element.ToolTip = name;
        System.Windows.Automation.AutomationProperties.SetName(element, name);
        element.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _pressAt = e.GetPosition(this);
            e.Handled = true;
        };
        element.PreviewMouseLeftButtonUp += (_, _) => _pressAt = null;
        element.MouseMove += (_, e) =>
        {
            if (_pressAt is not { } start || e.LeftButton != MouseButtonState.Pressed)
                return;
            var delta = e.GetPosition(this) - start;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance
                && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
                return;
            _pressAt = null;
            var opacity = element.Opacity;
            element.Opacity = DraggedOpacity;
            DragDrop.DoDragDrop(element, data(), DragDropEffects.Move);
            element.Opacity = opacity;
        };
        return element;
    }

    private void Save(ButtonLayout layout)
    {
        var text = layout.Format();
        // После броска страница строится заново: менять настройки посреди обработки броска нельзя.
        Dispatcher.BeginInvoke(() => _settings.Update(s => _write(s, text)));
    }

    private sealed record ChipData(string Id, int Zone, int Index);
}

/// <summary>Убираемая часть места: показана ли сейчас и как это записать в настройки.</summary>
public sealed record LayoutPiece(string Id, string Name, string Icon, bool Shown, Func<AppSettings, bool, AppSettings> Set)
{
    public static LayoutPiece VolumeBlock(AppSettings s) =>
        new("volume", "Блок громкости", "Icon.VolumeUp", s.ShowVolumeBlock, (x, v) => x with { ShowVolumeBlock = v });
}
