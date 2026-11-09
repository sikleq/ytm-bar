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

    private HistoryWindow(TrackHistory history, Func<int, Task> undo, SettingsService settings)
    {
        _history = history;
        _undo = undo;
        _settings = settings;
        Title = "История действий";
        QuickTips.Attach(this);
        Icon = AppIcon.Image();
        Width = 420;
        Height = 480;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        Foreground = (Brush)FindResource("MenuText");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        Resources["Fg"] = Foreground;
        Resources["Hover"] = new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF));
        Resources["Pressed"] = new SolidColorBrush(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF));
        Resources["Active"] = new SolidColorBrush(Color.FromRgb(0xFF, 0x4E, 0x8C));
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
        var header = new Grid { Margin = new Thickness(14, 8, 8, 4), Background = Brushes.Transparent };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock { Text = Title, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(_pin, 1);
        header.Children.Add(_pin);
        var close = HeaderButton("Icon.Close", "Закрыть", Close);
        close.ToolTip = "Закрыть";
        Grid.SetColumn(close, 2);
        header.Children.Add(close);
        // Перетаскивание за заголовок; кнопки обрабатывают нажатие сами и сюда его не пускают.
        header.MouseLeftButtonDown += (_, _) => DragMove();
        DockPanel.SetDock(header, Dock.Top);

        var panel = new DockPanel();
        panel.Children.Add(header);
        panel.Children.Add(new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(12, 0, 12, 8),
            Content = _rows,
        });
        var root = new Grid { Margin = new Thickness(12) };
        root.Children.Add(new Border
        {
            Background = (Brush)FindResource("MenuSurface"),
            BorderBrush = (Brush)FindResource("MenuEdge"),
            BorderThickness = new Thickness(1),
            CornerRadius = UiScale.Card,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.45, Color = Colors.Black },
            Child = panel,
        });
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
        _rows.Children.Clear();
        var items = _history.Items;
        if (items.Count == 0)
        {
            _rows.Children.Add(new TextBlock
            {
                Text = "Пока пусто: здесь появятся отметки «нравится» и «не нравится» и переключённые песни.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)FindResource("MenuTextSubtle"),
                Margin = new Thickness(4, 12, 4, 0),
            });
            return;
        }
        foreach (var action in items)
            _rows.Children.Add(Row(action));
    }

    private Border Row(TrackAction action)
    {
        var grid = new Grid { Margin = new Thickness(0, 6, 0, 6) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var cover = new Border
        {
            Width = CoverDip,
            Height = CoverDip,
            CornerRadius = new CornerRadius(4),
            Margin = new Thickness(0, 0, 10, 0),
            Background = CoverBrush(action.Artwork),
        };
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = action.Title,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        text.Children.Add(new TextBlock
        {
            Text = $"{action.At:HH:mm}  {Describe(action.Kind)}  {action.Artist}",
            FontSize = UiScale.Small,
            Foreground = (Brush)FindResource("MenuTextSubtle"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        Grid.SetColumn(text, 1);

        UIElement right;
        if (action.Undone)
        {
            right = new TextBlock
            {
                Text = "Отменено",
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)FindResource("MenuTextSubtle"),
                Margin = new Thickness(10, 0, 4, 0),
            };
        }
        else
        {
            var button = new Button
            {
                Content = action.Kind == TrackActionKind.Switched ? "Включить снова" : "Отменить",
                Style = (Style)FindResource("DarkButton"),
                Margin = new Thickness(10, 0, 0, 0),
                ToolTip = UndoHint(action),
            };
            button.Click += async (_, _) => await _undo(action.Id);
            right = button;
        }
        Grid.SetColumn(right, 2);
        grid.Children.Add(cover);
        grid.Children.Add(text);
        grid.Children.Add(right);
        return new Border
        {
            Child = grid,
            BorderBrush = (Brush)FindResource("MenuEdge"),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Opacity = action.Undone ? 0.55 : 1,
        };
    }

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
