using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Карточка новой песни над виджетом (12.11.2026): обложка, название и исполнитель, сама гаснет через несколько секунд.
/// Фокус не забирает и мимо щелчков не ловит: щелчок по карточке открывает всплывающий плеер. Когда показывать — <see cref="TrackToast"/>.
/// </summary>
internal sealed class TrackToastWindow : Window
{
    private const double WidthDip = 300;
    private const double GapDip = 8;
    private const int CoverPixels = 96;
    private static readonly Duration FadeIn = new(TimeSpan.FromMilliseconds(160));
    private static readonly Duration FadeOut = new(TimeSpan.FromMilliseconds(320));

    private readonly Image _cover = new() { Width = 44, Height = 44, Stretch = Stretch.UniformToFill };
    private readonly TextBlock _title = new() { FontSize = UiScale.Body, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _artist = new() { FontSize = UiScale.Small, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly DispatcherTimer _hide = new();

    public TrackToastWindow(Action open)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        Width = WidthDip;
        Title = "YTM Bar: новая песня";
        PopupInk.Fill(Resources, SystemTheme.IsTaskbarLight());
        SetResourceReference(ForegroundProperty, "Fg");
        _artist.SetResourceReference(TextBlock.ForegroundProperty, "FgSubtle");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), Children = { _title, _artist } };
        var row = new DockPanel();
        var coverBox = new Border { CornerRadius = UiScale.Card, ClipToBounds = true, Child = _cover };
        coverBox.SetResourceReference(Border.BackgroundProperty, "Block");
        coverBox.Loaded += (_, _) => coverBox.Clip = new RectangleGeometry(new Rect(0, 0, 44, 44), UiScale.CardRadius, UiScale.CardRadius);
        DockPanel.SetDock(coverBox, Dock.Left);
        row.Children.Add(coverBox);
        row.Children.Add(text);
        var card = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = UiScale.Card,
            Padding = new Thickness(10),
            Child = row,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = "Открыть плеер",
        };
        card.SetResourceReference(Border.BackgroundProperty, "Surface");
        card.SetResourceReference(Border.BorderBrushProperty, "Edge");
        Content = card;
        MouseLeftButtonUp += (_, _) =>
        {
            HideNow();
            open();
        };
        _hide.Tick += (_, _) => FadeAway();
        SourceInitialized += (_, _) =>
        {
            // Не активироваться и не попадать в Alt+Tab: карточка не должна уводить фокус из игры или текста.
            var hwnd = new WindowInteropHelper(this).Handle;
            var style = Native.GetWindowLongPtr(hwnd, Native.GwlExStyle).ToInt64();
            Native.SetWindowLongPtr(hwnd, Native.GwlExStyle, new IntPtr(style | Native.WsExNoActivate | Native.WsExToolWindow));
        };
    }

    /// <summary>Показать песню над виджетом на <paramref name="duration"/>; уже видна — обновить и продлить.</summary>
    public void ShowTrack(PlayerState state, PixelRect widget, PixelRect workArea, TimeSpan duration)
    {
        // Тему панели могли сменить, пока карточка была скрыта.
        PopupInk.Fill(Resources, SystemTheme.IsTaskbarLight());
        _title.Text = state.Title;
        _artist.Text = state.Artist;
        _cover.Source = Cover(state.Artwork);
        BeginAnimation(OpacityProperty, null);
        if (!IsVisible)
        {
            Opacity = 0;
            Show();
        }
        UpdateLayout();
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var w = (int)(ActualWidth * scale);
        var h = (int)(ActualHeight * scale);
        var place = MiniPlacement.Above(widget, workArea, w, h, (int)(GapDip * scale));
        Native.SetWindowPos(new WindowInteropHelper(this).Handle, Native.HwndTopmost, place.Left, place.Top, w, h,
            Native.SwpNoActivate | Native.SwpShowWindow);
        BeginAnimation(OpacityProperty, new DoubleAnimation(1, FadeIn));
        _hide.Interval = duration;
        _hide.Stop();
        _hide.Start();
    }

    public void HideNow()
    {
        _hide.Stop();
        BeginAnimation(OpacityProperty, null);
        Hide();
    }

    private void FadeAway()
    {
        _hide.Stop();
        var fade = new DoubleAnimation(0, FadeOut);
        fade.Completed += (_, _) =>
        {
            if (Opacity < 0.01)
                Hide();
        };
        BeginAnimation(OpacityProperty, fade);
    }

    private static BitmapImage? Cover(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return null;
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = uri;
        image.DecodePixelWidth = CoverPixels;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.DownloadFailed += (_, e) => Log.Warn($"Обложка карточки не загрузилась: {e.ErrorException.Message}");
        return image;
    }

    /// <summary>
    /// Windows просит не беспокоить: игра или видео во весь экран, презентация, «Не беспокоить». Тогда карточку не показываем.
    /// </summary>
    public static bool UserIsBusy()
    {
        const int acceptsNotifications = 5;
        return SHQueryUserNotificationState(out var state) == 0 && state != acceptsNotifications;
    }

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);
}
