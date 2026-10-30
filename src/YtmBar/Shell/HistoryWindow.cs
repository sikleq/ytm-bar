using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Окно «История действий»: последние 100 отметок и переключений песен, сначала новые. У каждой строки своя
/// кнопка отмены: вернуть прежнюю отметку или снова включить песню. История живёт до перезапуска приложения.
/// </summary>
public sealed class HistoryWindow : Window
{
    private const double CoverDip = 40;
    private const int CoverDecodePixels = 80;
    private static HistoryWindow? _open;

    private readonly TrackHistory _history;
    private readonly Func<int, Task> _undo;
    private readonly StackPanel _rows = new();
    private readonly EventHandler _onChanged;

    private HistoryWindow(TrackHistory history, Func<int, Task> undo)
    {
        _history = history;
        _undo = undo;
        Title = "История действий";
        Icon = AppIcon.Image();
        Width = 480;
        Height = 560;
        MinWidth = 360;
        MinHeight = 240;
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
        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(12, 8, 12, 8),
            Content = _rows,
        };
        _onChanged = (_, _) => Dispatcher.BeginInvoke(Rebuild);
        history.Changed += _onChanged;
        Closed += (_, _) => history.Changed -= _onChanged;
        Rebuild();
    }

    /// <summary>Открыть окно (или поднять уже открытое).</summary>
    public static void Show(TrackHistory history, Func<int, Task> undo)
    {
        if (_open is { } window)
        {
            window.Activate();
            return;
        }
        _open = new HistoryWindow(history, undo);
        _open.Closed += (_, _) => _open = null;
        _open.Show();
        _open.Activate();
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
            FontSize = 11.5,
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
