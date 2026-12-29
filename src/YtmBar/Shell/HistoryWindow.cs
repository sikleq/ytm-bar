using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Окно «История действий»: последние 100 отметок и переключений песен, сначала новые. У каждой строки своя
/// кнопка отмены: вернуть прежнюю отметку или снова включить песню. История живёт до перезапуска приложения.
/// Всплывает над виджетом, закрывается крестиком, Esc или щелчком мимо; закреплённое остаётся открытым.
/// </summary>
public sealed class HistoryWindow : Window
{
    private const double CoverDip = 40;
    private const int CoverDecodePixels = 80;
    private const double GapDip = 8;
    private const double RowDip = 56;
    private const int RowsBeforeScroll = 8;
    private const double BadgeDip = 20;
    private const double ButtonDip = 116;
    // Щелчок по кнопке виджета сначала закрывает окно (оно теряет фокус), и он же открыл бы его снова.
    private static readonly TimeSpan ReopenGuard = TimeSpan.FromMilliseconds(250);
    private static HistoryWindow? _open;
    private static DateTime _closedAt;

    private readonly TrackHistory _history;
    private readonly Func<int, Task> _undo;
    private readonly StackPanel _rows = new();
    private readonly EventHandler _onChanged;
    private readonly SettingsService _settings;
    private readonly Button _pin;
    private bool _closing;
    private bool _light;

    private HistoryWindow(TrackHistory history, Func<int, Task> undo, SettingsService settings)
    {
        _history = history;
        _undo = undo;
        _settings = settings;
        Title = "История действий";
        QuickTips.Attach(this);
        Icon = AppIcon.Image();
        Width = 420;
        // По строкам, до восьми; дальше прокрутка. Было 480 всегда, и под тремя строками пустовала половина окна.
        SizeToContent = SizeToContent.Height;
        Glyph.SetEven(this, true);
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        PopupInk.Fill(Resources, SystemTheme.IsTaskbarLight());
        SetResourceReference(ForegroundProperty, "Fg");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        SizeChanged += (_, e) =>
        {
            if (e.HeightChanged && IsVisible)
                WindowBottom.Keep(this, e.PreviousSize.Height, e.NewSize.Height);
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                Close();
        };
        Deactivated += (_, _) =>
        {
            if (!_settings.Current.HistoryPinned && !_closing)
                Close();
        };
        _pin = HeaderButton("Icon.Keep", "Закрепить", TogglePin);
        Content = Card();
        ShowPin();
        _onChanged = (_, _) => Dispatcher.BeginInvoke(Rebuild);
        history.Changed += _onChanged;
        // Закрытие снимает фокус, и Deactivated закрывал бы окно второй раз: это исключение.
        Closing += (_, _) => _closing = true;
        Closed += (_, _) =>
        {
            history.Changed -= _onChanged;
            _closedAt = DateTime.UtcNow;
            _open = null;
        };
        Rebuild();
    }

    /// <summary>Показать над виджетом (без места на панели: по центру экрана) или закрыть, если уже открыто.</summary>
    public static void Toggle(TrackHistory history, Func<int, Task> undo, SettingsService settings,
        (PixelRect Widget, PixelRect WorkArea)? placement)
    {
        if (_open is { } window)
        {
            window.Close();
            return;
        }
        if (DateTime.UtcNow - _closedAt < ReopenGuard)
            return;
        _open = new HistoryWindow(history, undo, settings);
        _open.ShowAt(placement);
    }

    private void ShowAt((PixelRect Widget, PixelRect WorkArea)? placement)
    {
        if (placement is null)
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Show();
        if (placement is { } p)
        {
            var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            var place = MiniPlacement.Above(p.Widget, p.WorkArea, (int)(ActualWidth * scale), (int)(ActualHeight * scale),
                (int)(GapDip * scale));
            Native.SetWindowPos(new WindowInteropHelper(this).Handle, Native.HwndTopmost, place.Left, place.Top, place.Width, place.Height,
                Native.SwpShowWindow);
        }
        Activate();
    }

    // Отступ вокруг карточки: под тень.
    private Grid Card()
    {
        var header = new Grid { Margin = new Thickness(12, 8, 8, 4), Background = Brushes.Transparent };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock { Text = Title, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(_pin, 1);
        header.Children.Add(_pin);
        var close = HeaderButton("Icon.Close", "Закрыть", Close);
        close.Tag = 17.33;
        close.ToolTip = "Закрыть";
        Grid.SetColumn(close, 2);
        header.Children.Add(close);
        // Перетаскивание за заголовок; кнопки обрабатывают нажатие сами и сюда его не пускают.
        header.MouseLeftButtonDown += (_, _) => DragMove();
        DockPanel.SetDock(header, Dock.Top);

        var panel = new DockPanel();
        panel.Children.Add(header);
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(12, 0, 12, 8),
            MaxHeight = RowsBeforeScroll * RowDip + 8,
            Content = _rows,
        };
        // Системная полоса прокрутки белая на любой теме; своя тонкая, видна при наведении.
        scroll.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = FindResource("SettingsScrollBar");
        panel.Children.Add(scroll);
        var root = new Grid { Margin = new Thickness(12) };
        var card = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = UiScale.Card,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.45, Color = Colors.Black },
            Child = panel,
        };
        card.SetResourceReference(Border.BackgroundProperty, "Surface");
        card.SetResourceReference(Border.BorderBrushProperty, "Edge");
        root.Children.Add(card);
        return root;
    }

    private Button HeaderButton(string icon, string name, Action click)
    {
        var button = new Button { Style = (Style)FindResource("SmallIconButton"), Content = FindResource(icon) };
        System.Windows.Automation.AutomationProperties.SetName(button, name);
        button.Click += (_, _) => click();
        return button;
    }

    private void TogglePin()
    {
        _settings.SaveQuietly(s => s with { HistoryPinned = !s.HistoryPinned });
        ShowPin();
    }

    private void ShowPin()
    {
        var pinned = _settings.Current.HistoryPinned;
        _pin.Content = FindResource(pinned ? "Icon.KeepFilled" : "Icon.Keep");
        _pin.Foreground = (Brush)FindResource(pinned ? "Active" : "Fg");
        _pin.ToolTip = pinned ? "Открепить: закрывать при клике мимо" : "Закрепить: не закрывать при клике мимо";
    }

    private void Rebuild()
    {
        // Закреплённое окно могло пережить смену темы панели: цвета берутся заново вместе со строками.
        _light = SystemTheme.IsTaskbarLight();
        PopupInk.Fill(Resources, _light);
        ShowPin();
        _rows.Children.Clear();
        var items = _history.Items;
        if (items.Count == 0)
        {
            _rows.Children.Add(new TextBlock
            {
                Text = "Пока пусто: здесь появятся отметки «нравится» и «не нравится» и переключённые песни.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)FindResource("MenuTextSubtle"),
                Margin = new Thickness(0, 4, 0, 8),
            });
            return;
        }
        foreach (var action in items)
            _rows.Children.Add(Row(action, first: _rows.Children.Count == 0));
    }

    private Border Row(TrackAction action, bool first)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var cover = new Border
        {
            Width = CoverDip,
            Height = CoverDip,
            CornerRadius = new CornerRadius(4),
            Background = CoverBrush(action.Artwork),
        };
        // Что сделали — значком на углу обложки, словами в подсказке: текст «Переключена» отнимал место у исполнителя.
        var badge = new Border
        {
            Width = BadgeDip,
            Height = BadgeDip,
            CornerRadius = new CornerRadius(BadgeDip / 2),
            Background = new SolidColorBrush(PopupInk.Surface(_light) with { A = 0xFF }),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, -5, -5),
            ToolTip = Describe(action.Kind),
            Child = new Glyph
            {
                Size = 14.67,
                Data = (Geometry)FindResource(BadgeIcon(action)),
                Fill = (Brush)FindResource("Fg"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        System.Windows.Automation.AutomationProperties.SetName(badge, Describe(action.Kind));
        var picture = new Grid
        {
            Width = CoverDip,
            Height = CoverDip,
            Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Children = { cover, badge },
        };
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = action.Title,
            FontSize = UiScale.Small,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        var time = new TextBlock { Text = $"{action.At:HH:mm}", FontSize = UiScale.Small, Foreground = (Brush)FindResource("FgSubtle"), Margin = new Thickness(0, 0, 10, 0) };
        System.Windows.Documents.Typography.SetNumeralAlignment(time, FontNumeralAlignment.Tabular);
        DockPanel.SetDock(time, Dock.Left);
        var artist = new TextBlock
        {
            Text = action.Artist,
            FontSize = UiScale.Small,
            Foreground = (Brush)FindResource("FgSubtle"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        text.Children.Add(new DockPanel { Margin = new Thickness(0, 1, 0, 0), Children = { time, artist } });
        Grid.SetColumn(text, 1);

        UIElement right;
        if (action.Undone)
        {
            right = new TextBlock
            {
                Text = "Отменено",
                Width = ButtonDip,
                FontSize = UiScale.Small,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)FindResource("FgSubtle"),
                Margin = new Thickness(10, 0, 0, 0),
            };
        }
        else
        {
            var button = new Button
            {
                Content = action.Kind == TrackActionKind.Switched ? "Включить снова" : "Отменить",
                Style = (Style)FindResource("DarkButton"),
                Width = ButtonDip,
                Padding = new Thickness(0),
                FontSize = UiScale.Small,
                Margin = new Thickness(10, 0, 0, 0),
                ToolTip = UndoHint(action),
            };
            button.Click += async (_, _) => await _undo(action.Id);
            right = button;
        }
        Grid.SetColumn(right, 2);
        grid.Children.Add(picture);
        grid.Children.Add(text);
        grid.Children.Add(right);
        return new Border
        {
            Child = grid,
            Height = RowDip,
            BorderBrush = (Brush)FindResource("Edge"),
            BorderThickness = new Thickness(0, first ? 0 : 1, 0, 0),
            Opacity = action.Undone ? 0.55 : 1,
        };
    }

    // Снятая отметка — пустой палец той отметки, что была.
    private static string BadgeIcon(TrackAction action) => action.Kind switch
    {
        TrackActionKind.Like => "Icon.ThumbUpFilled",
        TrackActionKind.Dislike => "Icon.ThumbDownFilled",
        TrackActionKind.RemoveLike => action.Before == LikeStatus.Dislike ? "Icon.ThumbDown" : "Icon.ThumbUp",
        _ => "Icon.SkipNext",
    };

    private static string Describe(TrackActionKind kind) => kind switch
    {
        TrackActionKind.Like => "«Нравится»",
        TrackActionKind.Dislike => "«Не нравится»",
        TrackActionKind.RemoveLike => "Снята отметка",
        _ => "Переключена",
    };

    private static string UndoHint(TrackAction action) => action.Kind switch
    {
        TrackActionKind.Switched => "Включить эту песню снова",
        _ => action.Before switch
        {
            LikeStatus.Like => "Вернуть «Нравится»",
            LikeStatus.Dislike => "Вернуть «Не нравится» (песня не переключится)",
            _ => "Снять отметку",
        },
    };

    private Brush CoverBrush(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return (Brush)FindResource("MenuHover");
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = uri;
        image.DecodePixelWidth = CoverDecodePixels;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        return new ImageBrush(image) { Stretch = Stretch.UniformToFill };
    }
}
