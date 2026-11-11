using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>Что показывать на рисунках редактора: песня, вид блоков и ширина виджета на панели задач.</summary>
public sealed record EditorScene(Func<PlayerState> State, Func<BlockLook?> Look, Func<bool> WidgetCompact)
{
    public static EditorScene Empty { get; } = new(() => PlayerState.Empty, () => null, () => true);
}

/// <summary>
/// Рисунки для редактора кнопок: виджет на панели, всплывающий плеер и окно с сайтом. Собраны из тех же стилей, кнопок,
/// размеров и цветов, что настоящие (Controls.xaml, TaskbarWidget.xaml, FlyoutWindow.xaml, APP_CSS в player.js), с песней,
/// которая сейчас играет: владелец просил видеть их «такими же, как сейчас в панели» (09.11.2026).
/// </summary>
public static class ButtonLayoutDrawings
{
    private const double WidgetHeight = 40;
    private const double CompactWidgetWidth = 330;
    private const double WideWidgetWidth = 470;
    private const double FlyoutCardWidth = 394;
    private const double PageWidth = 1120;
    private const double PageCenterWidth = 400;
    private const double SampleProgress = 0.35;
    private static readonly Brush DarkTaskbar = ButtonLayoutEditor.Frozen(Color.FromRgb(0x20, 0x20, 0x20));
    private static readonly Brush LightTaskbar = ButtonLayoutEditor.Frozen(Color.FromRgb(0xEE, 0xEE, 0xEE));
    private static readonly Brush SiteBackground = ButtonLayoutEditor.Frozen(Color.FromRgb(0x03, 0x03, 0x03));
    private static readonly Brush SiteBar = ButtonLayoutEditor.Frozen(Color.FromRgb(0x21, 0x21, 0x21));
    private static readonly Brush SiteLine = ButtonLayoutEditor.Frozen(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
    private static readonly Brush SiteStub = ButtonLayoutEditor.Frozen(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
    private static readonly Brush SiteRed = ButtonLayoutEditor.Frozen(Color.FromRgb(0xFF, 0x00, 0x33));
    private static readonly string[] SampleChips = ["Все", "Популярное", "Редкие треки", "Спокойное", "Бодрое"];

    public static readonly IReadOnlyDictionary<string, (string Icon, string Name)> WidgetLooks = new Dictionary<string, (string, string)>
    {
        [WidgetButtons.Like] = ("Icon.ThumbUp", "Нравится"),
        [WidgetButtons.Mix] = ("Icon.Sensors", "Микс по песне"),
        [WidgetButtons.Clip] = ("Icon.SmartDisplay", "Клип над панелью"),
        [WidgetButtons.Copy] = ("Icon.ContentCopy", "Скопировать ссылку на трек"),
        [WidgetButtons.History] = ("Icon.History", "История действий"),
        [WidgetButtons.Dislike] = ("Icon.ThumbDown", "Не нравится"),
        [WidgetButtons.Previous] = ("Icon.SkipPrevious", "Предыдущий"),
        [WidgetButtons.Play] = ("Icon.PlayArrow", "Играть и пауза"),
        [WidgetButtons.Next] = ("Icon.SkipNext", "Следующий"),
    };

    public static readonly IReadOnlyDictionary<string, (string Icon, string Name)> FlyoutLooks = new Dictionary<string, (string, string)>
    {
        [FlyoutButtons.Cover] = ("Icon.MusicNote", "Обложка"),
        [FlyoutButtons.Title] = ("Icon.QueueMusic", "Название и исполнитель"),
        [FlyoutButtons.Seek] = ("Icon.Forward10", "Перемотка"),
        [FlyoutButtons.Chips] = ("Icon.Tune", "Фильтры микса"),
        [FlyoutButtons.Like] = ("Icon.ThumbUp", "Нравится"),
        [FlyoutButtons.Pin] = ("Icon.Keep", "Закрепить окно"),
        [FlyoutButtons.Dislike] = ("Icon.ThumbDown", "Не нравится"),
        [FlyoutButtons.Volume] = ("Icon.VolumeUp", "Громкость"),
        [FlyoutButtons.Mix] = ("Icon.Sensors", "Микс по песне"),
        [FlyoutButtons.Shuffle] = ("Icon.Shuffle", "Перемешать очередь"),
        [FlyoutButtons.Previous] = ("Icon.SkipPrevious", "Предыдущий"),
        [FlyoutButtons.Play] = ("Icon.PlayArrow", "Играть и пауза"),
        [FlyoutButtons.Next] = ("Icon.SkipNext", "Следующий"),
        [FlyoutButtons.Repeat] = ("Icon.Repeat", "Повтор"),
        [FlyoutButtons.Copy] = ("Icon.ContentCopy", "Скопировать ссылку на трек"),
        [FlyoutButtons.Clip] = ("Icon.SmartDisplay", "Клип над панелью"),
        [FlyoutButtons.Open] = ("Icon.OpenInNew", "Открыть YouTube Music"),
    };

    public static readonly IReadOnlyDictionary<string, (string Icon, string Name)> PageLooks = new Dictionary<string, (string, string)>
    {
        [PageButtons.Shuffle] = ("Icon.Shuffle", "Перемешать (кнопка сайта)"),
        [PageButtons.Repeat] = ("Icon.Repeat", "Повтор (кнопка сайта)"),
        [PageButtons.SeekBack] = ("Icon.Replay10", "Назад на 10 секунд"),
        [PageButtons.SeekForward] = ("Icon.Forward10", "Вперёд на 10 секунд"),
        [PageButtons.Mix] = ("Icon.Sensors", "Микс по песне"),
        [PageButtons.Clip] = ("Icon.SmartDisplay", "Клип над панелью"),
        [PageButtons.Queue] = ("Icon.QueueMusic", "Очередь"),
        [PageButtons.Lyrics] = ("Icon.Lyrics", "Текст песни"),
        [PageButtons.History] = ("Icon.History", "История действий"),
    };

    public static ButtonLayoutEditor Widget(SettingsService settings, EditorScene scene) => new(settings, WidgetButtons.Set,
        s => s.WidgetButtons, (s, text) => s with { WidgetButtons = text }, WidgetLooks, e => DrawWidget(e, scene, settings.Current),
        [LayoutPiece.VolumeBlock(settings.Current)]);

    public static ButtonLayoutEditor Flyout(SettingsService settings, EditorScene scene) => new(settings, FlyoutButtons.Set,
        s => FlyoutButtons.From(s).Format(), (s, text) => s with { FlyoutRows = text }, FlyoutLooks, e => DrawFlyout(e, scene, settings.Current));

    public static ButtonLayoutEditor Page(SettingsService settings, EditorScene scene) => new(settings, PageButtons.Set,
        s => s.PageButtons, (s, text) => s with { PageButtons = text }, PageLooks, e => DrawPage(e, scene));

    // ---------- Виджет ----------

    // Узкий виджет показывает вторые кнопки поверх названия при наведении: рисунок в двух состояниях. Широкий — в одном.
    private static FrameworkElement DrawWidget(ButtonLayoutEditor e, EditorScene scene, AppSettings settings)
    {
        var light = SystemTheme.IsTaskbarLight();
        var ink = Ink(light);
        var theme = BlockTheme.From(settings);
        var look = scene.Look() ?? BlockLook.Create(theme, [], ink);
        var state = scene.State();
        var compact = scene.WidgetCompact();
        var panel = new StackPanel();
        var r = panel.Resources;
        r["Fg"] = Tint(ink, 0xFF);
        r["FgSubtle"] = Tint(ink, 0xB3);
        r["Hover"] = Tint(ink, 0x1F);
        r["Pressed"] = Tint(ink, 0x12);
        r["CoverBack"] = Tint(ink, 0x33);
        r["Block"] = look.Block;
        r["BlockHover"] = look.BlockHover;
        r["Active"] = Tint(Color.FromRgb(0xFF, 0x4E, 0x8C), 0xFF);
        var stage = new StackPanel();
        if (compact)
            stage.Children.Add(StateCaption("Обычно", top: false));
        stage.Children.Add(Taskbar(light, WithVolume(e, WidgetBody(e, state, look, compact, hovered: false), look)));
        if (compact)
        {
            stage.Children.Add(StateCaption("При наведении на название", top: true));
            stage.Children.Add(Taskbar(light, WithVolume(e, WidgetBody(e, state, look, compact, hovered: true), look)));
        }
        panel.Children.Add(e.Scene(stage, id => WidgetFace(e, id, inline: false, state.Playing), light ? LightTaskbar : DarkTaskbar));
        // Лава в рисунке — под форму каждого блока, как на панели.
        look.FitAll(panel);
        return panel;
    }

    // Блок громкости стоит справа от виджета через зазор 4, как на панели (TaskbarHost.GroupGapDip).
    private static StackPanel WithVolume(ButtonLayoutEditor e, FrameworkElement widget, BlockLook look)
    {
        var volume = e.Piece("volume", VolumeBlock(look), new Size(TaskbarVolume.WidthDip, WidgetHeight));
        volume.Margin = new Thickness(4, 0, 0, 0);
        volume.VerticalAlignment = VerticalAlignment.Center;
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { widget, volume } };
    }

    // Как TaskbarVolume: блок шириной 40 со значком громкости 20.
    private static Border VolumeBlock(BlockLook look)
    {
        var glyph = new Path { Data = (Geometry)Application.Current.FindResource("Icon.VolumeUp") };
        glyph.SetResourceReference(Shape.FillProperty, "Fg");
        var block = new Border
        {
            Width = TaskbarVolume.WidthDip,
            Height = WidgetHeight,
            CornerRadius = new CornerRadius(look.Theme.Radius),
            BorderThickness = new Thickness(look.Edge is null ? 0 : 1),
            BorderBrush = look.Edge,
            Child = new Viewbox { Width = 20, Height = 20, Child = new Canvas { Width = 960, Height = 960, Children = { glyph } } },
        };
        block.SetResourceReference(Border.BackgroundProperty, "Block");
        block.MouseEnter += (_, _) => block.SetResourceReference(Border.BackgroundProperty, "BlockHover");
        block.MouseLeave += (_, _) => block.SetResourceReference(Border.BackgroundProperty, "Block");
        return block;
    }

    // Подпись состояния над полосой панели: по центру, мелко.
    private static TextBlock StateCaption(string text, bool top) => new()
    {
        Text = text,
        FontSize = UiScale.Small,
        Foreground = (Brush)Application.Current.FindResource("MenuTextSubtle"),
        HorizontalAlignment = HorizontalAlignment.Center,
        Margin = new Thickness(0, top ? 16 : 0, 0, 8),
    };

    // Кусок панели задач вокруг виджета: тот же цвет, что у панели в тёмной и светлой теме Windows.
    private static Border Taskbar(bool light, FrameworkElement child) => new()
    {
        Background = light ? LightTaskbar : DarkTaskbar,
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(14, 4, 14, 4),
        MinHeight = 48,
        HorizontalAlignment = HorizontalAlignment.Center,
        Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 2, Opacity = 0.35, Color = Colors.Black },
        Child = child,
    };

    // Как TaskbarWidget.xaml: блок с обложкой и названием, зазор 4, блок кнопок.
    private static Grid WidgetBody(ButtonLayoutEditor e, PlayerState state, BlockLook look, bool compact, bool hovered)
    {
        var theme = look.Theme;
        var radius = new CornerRadius(theme.Radius);
        var edge = new Thickness(look.Edge is null ? 0 : 1);
        var root = new Grid { Height = WidgetHeight, Width = compact ? CompactWidgetWidth : WideWidgetWidth };
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(CoverBox(state, 32, theme.CoverRadius, 18, "CoverBack", new Thickness(0, 0, 9, 0)));
        var text = SongText(state, UiScale.Small, UiScale.Small, 1);
        text.Margin = new Thickness(0, 0, theme.ContentInset * 2, 0);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        if (compact && hovered)
        {
            text.Visibility = Visibility.Hidden;
            var hover = e.Lane(WidgetButtons.HoverZone, id => WidgetFace(e, id, inline: true, state.Playing), 120);
            hover.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetColumn(hover, 1);
            grid.Children.Add(hover);
        }
        var progress = Progress(state, 2);
        Grid.SetColumnSpan(progress, 2);
        grid.Children.Add(progress);
        var info = new Border
        {
            Style = (Style)e.FindResource("HoverBlock"),
            CornerRadius = radius,
            BorderThickness = edge,
            BorderBrush = look.Edge,
            Padding = new Thickness(4, 0, 4, 0),
            Child = grid,
        };
        // Линия прогресса обрезана скруглёнными углами, как в настоящем виджете.
        info.SizeChanged += (_, a) => info.Clip = new RectangleGeometry(new Rect(a.NewSize), theme.Radius, theme.Radius);
        root.Children.Add(info);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (!compact)
            buttons.Children.Add(e.Lane(WidgetButtons.HoverZone, id => WidgetFace(e, id, inline: false, state.Playing)));
        buttons.Children.Add(e.Lane(WidgetButtons.MainZone, id => WidgetFace(e, id, inline: false, state.Playing)));
        var controls = new Border
        {
            Style = (Style)e.FindResource("BlockArea"),
            CornerRadius = radius,
            BorderThickness = edge,
            BorderBrush = look.Edge,
            Padding = new Thickness(theme.ContentInset, 0, theme.ContentInset, 0),
            Child = buttons,
        };
        Grid.SetColumn(controls, 2);
        root.Children.Add(controls);
        return root;
    }

    // Предыдущий, пауза и следующий шире прочих; в узком виде кнопки над названием ещё уже (24).
    private static FrameworkElement WidgetFace(ButtonLayoutEditor e, string id, bool inline, bool playing)
    {
        if (id == ButtonLayout.Separator)
            return Separator(14, 3, "FgSubtle", 0.45);
        var main = id is WidgetButtons.Previous or WidgetButtons.Play or WidgetButtons.Next;
        var button = IconButton(e, main ? "IconButton" : "SmallIconButton", id == WidgetButtons.Play ? PlayIcon(e, playing) : e.IconOf(id));
        if (inline)
            button.Width = 24;
        return button;
    }

    // ---------- Всплывающий плеер ----------

    // Конструктор «ряды и ячейки» (просьба владельца 09.11.2026): карточка плеера из рядов, каждый ряд в пунктирной рамке —
    // в него бросают кнопки и части, крестик убирает ряд, «Добавить ряд» — новый снизу. Ряд рисует тот же RowPanel,
    // что и настоящий плеер, поэтому растяжки, крупная обложка и «таблетка» вокруг «играть» выглядят так же.
    private static FrameworkElement DrawFlyout(ButtonLayoutEditor e, EditorScene scene, AppSettings settings)
    {
        var light = SystemTheme.IsTaskbarLight();
        var ink = Ink(light);
        var state = scene.State();
        var panel = new StackPanel();
        var r = panel.Resources;
        r["Fg"] = Tint(ink, 0xFF);
        r["FgSubtle"] = Tint(ink, 0xA6);
        r["Block"] = Tint(ink, 0x14);
        r["BlockHover"] = Tint(ink, 0x1F);
        r["Hover"] = Tint(ink, 0x1F);
        r["Pressed"] = Tint(ink, 0x12);
        r["Track"] = Tint(ink, 0x33);
        r["Edge"] = Tint(ink, 0x26);
        r["OnAccent"] = Tint(light ? Colors.White : Color.FromRgb(0x14, 0x14, 0x14), 0xFF);
        r["Surface"] = Tint(light ? Color.FromRgb(0xF3, 0xF3, 0xF3) : Color.FromRgb(0x1C, 0x1C, 0x1C), 0xF2);
        r["Active"] = Tint(Color.FromRgb(0xFF, 0x4E, 0x8C), 0xFF);

        var rows = new StackPanel();
        for (var i = 0; i < e.RowCount; i++)
            rows.Children.Add(FlyoutRowLane(e, i, state));
        var stage = new StackPanel { Children = { Card(rows, new Thickness(14, 14, 14, 12)) } };
        if (e.RowCount < ButtonLayout.MaxRows)
            stage.Children.Add(AddRowButton(e));
        panel.Children.Add(e.Scene(stage, id => FlyoutShelfFace(e, id, state), (Brush)r["Surface"]));
        return panel;
    }

    private const double RowGap = 14;
    private const double BigCoverHeight = 200;

    private static Grid FlyoutRowLane(ButtonLayoutEditor e, int index, PlayerState state)
    {
        var ids = e.Row(index);
        var bigCover = FlyoutButtons.IsBigCover(ids);
        var row = new RowPanel { MinHeight = 32 };
        row.SetResourceReference(RowPanel.PillBrushProperty, "Block");
        var lane = e.LaneIn(index, id => FlyoutFace(e, id, state, bigCover), row, 120);
        var pill = FlyoutButtons.PillRange(ids);
        var cells = row.Children.OfType<FrameworkElement>().ToList();
        if (ids.Count == 0 && cells.Count == 1)
            RowPanel.SetStretch(cells[0], true);
        for (var i = 0; i < ids.Count && i < cells.Count; i++)
        {
            RowPanel.SetStretch(cells[i], FlyoutButtons.Stretches(ids[i]) || ids[i] == FlyoutButtons.Cover && bigCover);
            RowPanel.SetInPill(cells[i], pill is { } p && i >= p.Start && i <= p.End);
            if (ids[i] == FlyoutButtons.Title)
                cells[i].Margin = new Thickness(i > 0 && ids[i - 1] == FlyoutButtons.Cover ? 12 : 0, 0, 6, 0);
        }

        var frame = new Grid { Margin = new Thickness(0, index == 0 ? 0 : RowGap, 0, 0) };
        var outline = new Rectangle { RadiusX = 9, RadiusY = 9, StrokeThickness = 1, StrokeDashArray = [4, 3], Margin = new Thickness(-6, -5, -6, -5), IsHitTestVisible = false };
        outline.SetResourceReference(Shape.StrokeProperty, "Track");
        frame.Children.Add(outline);
        frame.Children.Add(lane);
        if (e.RowCount > 1)
        {
            var close = RemoveRowButton(e, index);
            frame.Children.Add(close);
            frame.MouseEnter += (_, _) => close.Opacity = 1;
            frame.MouseLeave += (_, _) => close.Opacity = 0;
        }
        return frame;
    }

    // Крестик в углу ряда: виден, пока курсор над рядом. Кнопки убранного ряда уходят на полку.
    private static Border RemoveRowButton(ButtonLayoutEditor e, int index)
    {
        var glyph = new Path { Data = (Geometry)Application.Current.FindResource("Icon.Close") };
        glyph.SetResourceReference(Shape.FillProperty, "Fg");
        var close = new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, -14, -16, 0),
            Opacity = 0,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = "Убрать ряд: его кнопки уйдут на полку",
            Child = new Viewbox { Width = 10, Height = 10, Child = new Canvas { Width = 960, Height = 960, Children = { glyph } } },
        };
        close.SetResourceReference(Border.BackgroundProperty, "Surface");
        close.SetResourceReference(Border.BorderBrushProperty, "Edge");
        close.MouseLeftButtonUp += (_, args) =>
        {
            args.Handled = true;
            e.RemoveRow(index);
        };
        return close;
    }

    private static Button AddRowButton(ButtonLayoutEditor e)
    {
        var glyph = new Path { Data = (Geometry)Application.Current.FindResource("Icon.Add") };
        glyph.SetBinding(Shape.FillProperty, new System.Windows.Data.Binding(nameof(Control.Foreground))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1),
        });
        var button = new Button
        {
            Style = (Style)Application.Current.FindResource("StageButton"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 14, 0, 0),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new Viewbox { Width = 14, Height = 14, Child = new Canvas { Width = 960, Height = 960, Children = { glyph } } },
                    new TextBlock { Text = "Добавить ряд", Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center },
                },
            },
        };
        System.Windows.Automation.AutomationProperties.SetName(button, "Добавить ряд");
        button.Click += (_, _) => e.AddRow();
        return button;
    }

    private static Border Card(FrameworkElement child, Thickness padding)
    {
        var card = new Border
        {
            Width = FlyoutCardWidth,
            CornerRadius = UiScale.Card,
            BorderThickness = new Thickness(1),
            Padding = padding,
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.45, Color = Colors.Black },
            Child = child,
        };
        card.SetResourceReference(Border.BackgroundProperty, "Surface");
        card.SetResourceReference(Border.BorderBrushProperty, "Edge");
        return card;
    }

    private static Grid SeekRow(PlayerState state)
    {
        var row = new Grid { IsHitTestVisible = false, MinWidth = 160 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
        var (position, duration) = SampleTimes(state);
        row.Children.Add(Small(TimeText.Format(position), HorizontalAlignment.Left));
        var slider = new Slider { Minimum = 0, Maximum = 1, Value = ProgressOf(state) };
        slider.SetResourceReference(FrameworkElement.StyleProperty, "ThinSlider");
        Grid.SetColumn(slider, 1);
        row.Children.Add(slider);
        var end = Small(TimeText.Format(duration), HorizontalAlignment.Right);
        Grid.SetColumn(end, 2);
        row.Children.Add(end);
        return row;
    }

    private static Border ChipsRow(ButtonLayoutEditor e, PlayerState state)
    {
        var chips = new StackPanel { Orientation = Orientation.Horizontal };
        var items = state.MixChips.Count > 0
            ? state.MixChips
            : SampleChips.Select((text, i) => new MixChip(text, i == 0)).ToList();
        foreach (var chip in items)
            chips.Children.Add(new ToggleButton { Style = (Style)e.FindResource("Chip"), Content = chip.Text, IsChecked = chip.Selected });
        return new Border { ClipToBounds = true, IsHitTestVisible = false, MinWidth = 120, Child = chips };
    }

    // Часть целиком ловит мышь, чтобы её можно было взять за любое место (сама картинка части мышь не видит).
    private static Border Grab(FrameworkElement look) => new() { Background = Brushes.Transparent, Child = look };

    // Как в FlyoutWindow.xaml: предыдущий и следующий крупнее, «играть» — белый круг, у «открыть» глиф выше соседей (размер 18).
    private static FrameworkElement FlyoutFace(ButtonLayoutEditor e, string id, PlayerState state, bool bigCover)
    {
        switch (id)
        {
            case ButtonLayout.Separator:
                return Separator(14, 2, "FgSubtle", 0.45);
            case ButtonLayout.Spacer:
                return EditorSpacer();
            case FlyoutButtons.Cover:
                var cover = CoverBox(state, 56, 8, 26, "Block", new Thickness(0));
                if (bigCover)
                {
                    cover.Width = double.NaN;
                    cover.Height = BigCoverHeight;
                }
                return Grab(cover);
            case FlyoutButtons.Title:
                return Grab(SongText(state, UiScale.Body, UiScale.Small, 2));
            case FlyoutButtons.Seek:
                return Grab(SeekRow(state));
            case FlyoutButtons.Chips:
                return Grab(ChipsRow(e, state));
            case FlyoutButtons.Play:
                return IconButton(e, "PlayButton", PlayIcon(e, state.Playing));
            case FlyoutButtons.Previous or FlyoutButtons.Next:
                var big = IconButton(e, "IconButton", e.IconOf(id));
                big.Width = 36;
                big.Height = 36;
                big.Tag = 22.0;
                big.Margin = new Thickness(4, 0, 4, 0);
                return big;
            default:
                var button = IconButton(e, "SmallIconButton", e.IconOf(id));
                if (id == FlyoutButtons.Open)
                    button.Tag = 18.0;
                return button;
        }
    }

    // Растяжка на рисунке: в настоящем плеере её не видно, здесь — тонкий пунктир со стрелками, чтобы её было за что взять.
    private static Border EditorSpacer()
    {
        var line = new Line { X1 = 0, X2 = 1, Stretch = Stretch.Fill, StrokeThickness = 1, StrokeDashArray = [2, 3], VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };
        line.SetResourceReference(Shape.StrokeProperty, "Track");
        var glyph = new Path { Data = (Geometry)Application.Current.FindResource("Icon.ArrowRange"), Opacity = 0.6 };
        glyph.SetResourceReference(Shape.FillProperty, "FgSubtle");
        var arrows = new Viewbox { Width = 16, Height = 16, Child = new Canvas { Width = 960, Height = 960, Children = { glyph } } };
        var holder = new Border { Background = Brushes.Transparent, MinWidth = 26, Height = 28, Child = new Grid { Children = { line, arrows } } };
        return holder;
    }

    // На полке части плеера — значок и название (сами они слишком большие), кнопки — как на рисунке.
    private static FrameworkElement FlyoutShelfFace(ButtonLayoutEditor e, string id, PlayerState state)
    {
        if (id is not (FlyoutButtons.Cover or FlyoutButtons.Title or FlyoutButtons.Seek or FlyoutButtons.Chips or ButtonLayout.Spacer))
            return FlyoutFace(e, id, state, bigCover: false);
        var glyph = new Path { Data = (Geometry)Application.Current.FindResource(e.IconKeyOf(id)) };
        glyph.SetResourceReference(Shape.FillProperty, "Fg");
        var text = new TextBlock { Text = id == ButtonLayout.Spacer ? "Растяжка" : FlyoutLooks[id].Name, FontSize = UiScale.Small, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        var chip = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 5, 10, 5),
            Margin = new Thickness(3),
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
    // ---------- Окно программы ----------

    // Как сайт с нашими правилами APP_CSS: верхняя панель с поиском, главная, панель плеера высотой 88 из трёх колонок.
    // Рисуется в настоящих размерах окна шириной 1100 и уменьшается под ширину вкладки.
    private static FrameworkElement DrawPage(ButtonLayoutEditor e, EditorScene scene)
    {
        var state = scene.State();
        var panel = new StackPanel();
        var r = panel.Resources;
        r["Fg"] = Tint(Colors.White, 0xFF);
        r["FgSubtle"] = Tint(Colors.White, 0xB8);
        r["Hover"] = Tint(Colors.White, 0x1A);
        r["Pressed"] = Tint(Colors.White, 0x12);
        r["OnAccent"] = Tint(Colors.Black, 0xFF);
        Func<string, FrameworkElement> face = id => PageFace(e, id);

        var window = new Grid { Width = PageWidth };
        window.RowDefinitions.Add(new RowDefinition { Height = new GridLength(64) });
        window.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        window.RowDefinitions.Add(new RowDefinition { Height = new GridLength(88) });
        window.Children.Add(PageNav(e, face));
        var home = PageHome();
        Grid.SetRow(home, 1);
        window.Children.Add(home);
        var bar = PageBar(e, state, face);
        Grid.SetRow(bar, 2);
        window.Children.Add(bar);
        var frame = new Border
        {
            Background = SiteBackground,
            BorderBrush = SiteLine,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Child = window,
        };
        frame.SizeChanged += (_, a) => frame.Clip = new RectangleGeometry(new Rect(a.NewSize), 10, 10);

        // Тень на внешней рамке: внутреннюю обрезают скруглённые углы, и тень пропала бы вместе с ними.
        var shadowed = new Border
        {
            Background = SiteBackground,
            CornerRadius = new CornerRadius(10),
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 3, Opacity = 0.4, Color = Colors.Black },
            Child = frame,
        };
        panel.Children.Add(e.Scene(new Viewbox
        {
            Child = shadowed,
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
        }, face, SiteBar));
        return panel;
    }

    private static DockPanel PageNav(ButtonLayoutEditor e, Func<string, FrameworkElement> face)
    {
        var nav = new DockPanel { Margin = new Thickness(16, 0, 16, 0), LastChildFill = false };
        var logo = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        logo.Children.Add(MenuGlyph());
        logo.Children.Add(new Ellipse { Width = 26, Height = 26, Fill = SiteRed, Margin = new Thickness(18, 0, 6, 0) });
        logo.Children.Add(SiteText("Music", 20, Colors.White, FontWeights.SemiBold));
        DockPanel.SetDock(logo, Dock.Left);
        nav.Children.Add(logo);

        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        right.Children.Add(e.Lane(3, face));
        right.Children.Add(new Ellipse { Width = 32, Height = 32, Fill = new SolidColorBrush(Color.FromRgb(0x7E, 0x57, 0xC2)), Margin = new Thickness(12, 0, 0, 0), ToolTip = "Кнопки сайта" });
        DockPanel.SetDock(right, Dock.Right);
        nav.Children.Add(right);

        var search = new Border
        {
            Width = 440,
            Height = 40,
            CornerRadius = new CornerRadius(8),
            Background = SiteStub,
            Margin = new Thickness(92, 0, 0, 0),
            Padding = new Thickness(14, 0, 14, 0),
            IsHitTestVisible = false,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { SearchGlyph(), SiteText("Поиск песен, альбомов, исполнителей", 15, Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF), FontWeights.Normal, 14) },
            },
        };
        DockPanel.SetDock(search, Dock.Left);
        nav.Children.Add(search);
        return nav;
    }

    // Главная: ряд фильтров и ряд обложек. Только фон, ничего не нажимается.
    private static StackPanel PageHome()
    {
        var chips = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 22) };
        foreach (var text in new[] { "Энергия", "Расслабление", "Тренировка", "Для работы", "Вечеринка", "Грусть" })
        {
            chips.Children.Add(new Border
            {
                Background = SiteStub,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 10, 0),
                Child = SiteText(text, 14, Colors.White, FontWeights.Medium),
            });
        }
        var covers = new StackPanel { Orientation = Orientation.Horizontal };
        for (var i = 0; i < 6; i++)
        {
            covers.Children.Add(new StackPanel
            {
                Margin = new Thickness(0, 0, 18, 0),
                Children =
                {
                    new Border { Width = 150, Height = 150, CornerRadius = new CornerRadius(12), Background = SiteStub },
                    new Border { Width = 110, Height = 10, CornerRadius = new CornerRadius(3), Background = SiteStub, Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left },
                    new Border { Width = 72, Height = 8, CornerRadius = new CornerRadius(3), Background = SiteStub, Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left },
                },
            });
        }
        return new StackPanel { Margin = new Thickness(96, 18, 0, 26), IsHitTestVisible = false, Children = { chips, covers } };
    }

    private static Border PageBar(ButtonLayoutEditor e, PlayerState state, Func<string, FrameworkElement> face)
    {
        var grid = new Grid { Margin = new Thickness(16, 0, 16, 0) };
        // Справа колонка по содержимому: кнопок туда можно набросать сколько угодно, обрезаться они не должны.
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(PageCenterWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var song = new DockPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        var cover = CoverBox(state, 56, 8, 26, "Hover", new Thickness(0, 0, 12, 0));
        DockPanel.SetDock(cover, Dock.Left);
        song.Children.Add(cover);
        var likes = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        likes.Children.Add(new Border { Width = 1, Height = 28, Background = SiteLine, Margin = new Thickness(0, 0, 4, 0) });
        likes.Children.Add(SiteButton(e, "Icon.ThumbDown"));
        likes.Children.Add(SiteButton(e, "Icon.ThumbUp"));
        DockPanel.SetDock(likes, Dock.Right);
        song.Children.Add(likes);
        song.Children.Add(SongText(state, 14, 13, 1));
        grid.Children.Add(song);

        var transport = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        transport.Children.Add(e.Lane(0, face));
        transport.Children.Add(SiteButton(e, "Icon.SkipPrevious", bright: true));
        var play = IconButton(e, "PlayButton", PlayIcon(e, state.Playing));
        play.Width = 46;
        play.Height = 46;
        play.Margin = new Thickness(8, 0, 8, 0);
        play.ToolTip = "Кнопка сайта";
        transport.Children.Add(play);
        transport.Children.Add(SiteButton(e, "Icon.SkipNext", bright: true));
        transport.Children.Add(e.Lane(1, face));
        var center = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { transport, SiteProgress(state) } };
        Grid.SetColumn(center, 1);
        grid.Children.Add(center);

        var modes = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        modes.Children.Add(e.Lane(2, face));
        modes.Children.Add(new Border { Width = 1, Height = 22, Background = SiteLine, Margin = new Thickness(6, 0, 6, 0) });
        modes.Children.Add(SiteButton(e, "Icon.VolumeUp"));
        modes.Children.Add(SiteSlider(112, state.Volume > 0 ? state.Volume / 100.0 : 0.6));
        Grid.SetColumn(modes, 2);
        grid.Children.Add(modes);

        return new Border { Background = SiteBar, BorderBrush = SiteLine, BorderThickness = new Thickness(0, 1, 0, 0), Child = grid };
    }

    private static Grid SiteProgress(PlayerState state)
    {
        var row = new Grid { Height = 24, IsHitTestVisible = false };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
        row.Children.Add(SiteSlider(double.NaN, ProgressOf(state)));
        var (position, duration) = SampleTimes(state);
        var time = SiteText($"{TimeText.Format(position)} / {TimeText.Format(duration)}", 12, Color.FromArgb(0xB8, 0xFF, 0xFF, 0xFF), FontWeights.Medium);
        time.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(time, 1);
        row.Children.Add(time);
        return row;
    }

    // Ползунок сайта: тонкая серая дорожка и белая заливка.
    private static Grid SiteSlider(double width, double fraction)
    {
        var grid = new Grid { Width = width, Height = 4, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0), IsHitTestVisible = false };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Clamp(fraction, 0.01, 1), GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Clamp(1 - fraction, 0, 1), GridUnitType.Star) });
        var track = new Border { CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)) };
        Grid.SetColumnSpan(track, 2);
        grid.Children.Add(track);
        grid.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = Brushes.White });
        return grid;
    }

    private static FrameworkElement PageFace(ButtonLayoutEditor e, string id) =>
        id == ButtonLayout.Separator ? Separator(22, 6, null, 1) : IconButton(e, "SiteIconButton", e.IconOf(id));

    // Кнопка самого сайта: её не перетащить, она только показывает, где стоят наши.
    private static Button SiteButton(ButtonLayoutEditor e, string icon, bool bright = false)
    {
        var button = IconButton(e, "SiteIconButton", e.FindResource(icon));
        button.ToolTip = "Кнопка сайта";
        if (bright)
            button.SetResourceReference(Control.ForegroundProperty, "Fg");
        return button;
    }

    // ---------- Общее ----------

    private static Button IconButton(ButtonLayoutEditor e, string style, object icon) =>
        new() { Style = (Style)e.FindResource(style), Content = icon };

    private static object PlayIcon(ButtonLayoutEditor e, bool playing) => e.FindResource(playing ? "Icon.Pause" : "Icon.PlayArrow");

    // Черта-разделитель в своём настоящем размере (1 + отступы); вокруг неё прозрачное поле, чтобы её можно было взять.
    private static Border Separator(double height, double gap, string? brushKey, double opacity)
    {
        var line = new Border { Width = 1, Height = height, Opacity = opacity, VerticalAlignment = VerticalAlignment.Center };
        if (brushKey is null)
            line.Background = SiteLine;
        else
            line.SetResourceReference(Border.BackgroundProperty, brushKey);
        return new Border { Width = 1 + gap * 2, Background = Brushes.Transparent, Child = line };
    }

    private static Grid CoverBox(PlayerState state, double size, double radius, double noteSize, string backKey, Thickness margin)
    {
        var box = new Grid { Width = size, Height = size, Margin = margin, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        var back = new Border { CornerRadius = new CornerRadius(radius) };
        back.SetResourceReference(Border.BackgroundProperty, backKey);
        var note = new Path { Data = (Geometry)Application.Current.FindResource("Icon.MusicNote") };
        note.SetResourceReference(Shape.FillProperty, "FgSubtle");
        back.Child = new Viewbox { Width = noteSize, Height = noteSize, Child = new Canvas { Width = 960, Height = 960, Children = { note } } };
        box.Children.Add(back);
        if (CoverImage(state.Artwork) is { } image)
            box.Children.Add(new Border { CornerRadius = new CornerRadius(radius), Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill } });
        return box;
    }

    // Обложка песни, которая сейчас играет; как в виджете, только по https.
    private static BitmapImage? CoverImage(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return null;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = uri;
            image.DecodePixelWidth = 112;
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            return image;
        }
        catch (Exception ex) when (ex is NotSupportedException or System.IO.IOException or InvalidOperationException)
        {
            Log.Warn($"Обложка для рисунка в настройках не загрузилась: {ex.Message}");
            return null;
        }
    }

    private static StackPanel SongText(PlayerState state, double titleSize, double artistSize, int titleLines)
    {
        var title = new TextBlock
        {
            Text = state.HasTrack ? state.Title : "Название песни",
            FontSize = titleSize,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = titleLines > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap,
            MaxHeight = titleLines > 1 ? 40 : double.PositiveInfinity,
        };
        title.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        var artist = new TextBlock
        {
            Text = state.HasTrack ? state.Artist : "Исполнитель",
            FontSize = artistSize,
            Margin = new Thickness(0, 1, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        artist.SetResourceReference(TextBlock.ForegroundProperty, "FgSubtle");
        return new StackPanel { VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Children = { title, artist } };
    }

    // Линия прогресса по нижнему краю блока названия.
    private static Grid Progress(PlayerState state, double height)
    {
        var fraction = ProgressOf(state);
        var grid = new Grid { Height = height, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(-4, 0, -4, 0), IsHitTestVisible = false };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(fraction, 0.001), GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(1 - fraction, 0.001), GridUnitType.Star) });
        var line = new Border { Opacity = 0.85 };
        line.SetResourceReference(Border.BackgroundProperty, "Fg");
        grid.Children.Add(line);
        return grid;
    }

    private static double ProgressOf(PlayerState state) =>
        state.Duration > 0 ? Math.Clamp((double)state.Position / state.Duration, 0, 1) : SampleProgress;

    private static (int Position, int Duration) SampleTimes(PlayerState state) =>
        state.Duration > 0 ? (state.Position, state.Duration) : (78, 223);

    private static TextBlock Small(string text, HorizontalAlignment align)
    {
        var block = new TextBlock { Text = text, FontSize = UiScale.Small, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = align };
        block.SetResourceReference(TextBlock.ForegroundProperty, "FgSubtle");
        return block;
    }

    private static TextBlock SiteText(string text, double size, Color color, FontWeight weight, double leftMargin = 0) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = weight,
        FontFamily = new FontFamily("Roboto, Segoe UI"),
        Foreground = new SolidColorBrush(color),
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(leftMargin, 0, 0, 0),
    };

    // Значки сайта, которых нет в наборе программы: три полоски меню и лупа поиска.
    private static Canvas MenuGlyph()
    {
        var glyph = new Canvas { Width = 24, Height = 24, VerticalAlignment = VerticalAlignment.Center };
        foreach (var y in new[] { 6.0, 11, 16 })
        {
            var line = new Rectangle { Width = 18, Height = 2, Fill = Brushes.White };
            Canvas.SetLeft(line, 3);
            Canvas.SetTop(line, y);
            glyph.Children.Add(line);
        }
        return glyph;
    }

    private static Canvas SearchGlyph()
    {
        var stroke = new SolidColorBrush(Color.FromArgb(0xB8, 0xFF, 0xFF, 0xFF));
        var ring = new Ellipse { Width = 13, Height = 13, Stroke = stroke, StrokeThickness = 2 };
        Canvas.SetLeft(ring, 2);
        Canvas.SetTop(ring, 2);
        return new Canvas
        {
            Width = 20,
            Height = 20,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { ring, new Line { X1 = 13, Y1 = 13, X2 = 18, Y2 = 18, Stroke = stroke, StrokeThickness = 2 } },
        };
    }

    private static Color Ink(bool light) => light ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White;

    private static Brush Tint(Color color, byte alpha) => ButtonLayoutEditor.Frozen(Color.FromArgb(alpha, color.R, color.G, color.B));
}
