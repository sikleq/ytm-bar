using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using YtmBar.Core;
using YtmBar.Player;

namespace YtmBar.Shell;

/// <summary>Что виджет просит сделать у приложения.</summary>
public sealed record WidgetActions(Action ToggleFlyout, Func<Task> ToggleMini, Action ShowMenu, Action ToggleHistory);

/// <summary>Плеер на панели задач: обложка, название, кнопки. Размещает его <see cref="TaskbarHost"/>.</summary>
public partial class TaskbarWidget : TaskbarChildWindow
{
    // Обычная ширина: название и обложка, вторые кнопки при наведении. Шире не растягивается, даже если место есть.
    public const double PreferredWidthDip = 320;
    public const double MinWidthDip = 210;
    // Уже этого вторые кнопки (микс, лайк, дизлайк, клип) переезжают в блок названия и видны при наведении.
    private const double InlineSecondaryMinWidthDip = 400;
    private const int CoverDecodePixels = 64;
    private static readonly Duration Fade = new(TimeSpan.FromMilliseconds(120));

    private readonly WidgetActions _actions;
    private PlayerBridge? _player;
    private PlayerState _state = PlayerState.Empty;
    private string _coverUrl = "";
    private bool? _compact;

    public TaskbarWidget(WidgetActions actions)
    {
        InitializeComponent();
        _actions = actions;
        // Подсказка показывается и у неактивной кнопки клипа, чтобы было понятно, почему она серая.
        ToolTipService.SetShowOnDisabled(ClipButton, true);
        SetCompact(true);
        Apply(_state);
    }

    public void Attach(PlayerBridge player) => _player = player;

    public void Apply(PlayerState state)
    {
        _state = state;
        TitleText.Text = state.WidgetTitle;
        ArtistText.Text = state.WidgetSubtitle;
        ShowPlaying(state.Playing);
        SetCover(state.Artwork);
        // Без песни отмечать и включать клип нечему.
        Secondary.IsEnabled = state.HasTrack;

        MixButton.Foreground = (Brush)FindResource(state.MixActive ? "Active" : "Fg");
        MixButton.ToolTip = state.MixActive ? "Выключить микс" : "Включить микс по этой песне";
        LikeButton.Content = FindResource(state.Like == LikeStatus.Like ? "Icon.ThumbUpFilled" : "Icon.ThumbUp");
        LikeButton.ToolTip = state.Like == LikeStatus.Like ? "Убрать отметку «Нравится»" : "Нравится";
        DislikeButton.Content = FindResource(state.Like == LikeStatus.Dislike ? "Icon.ThumbDownFilled" : "Icon.ThumbDown");
        DislikeButton.ToolTip = state.Like == LikeStatus.Dislike ? "Убрать отметку «Не нравится»" : "Не нравится";
        ClipButton.Content = FindResource(state.Mini ? "Icon.SmartDisplayFilled" : "Icon.SmartDisplay");
        ClipButton.ToolTip = state.Mini ? "Скрыть клип" : "Показать клип над панелью";
        ClipButton.IsEnabled = state.HasVideo || state.Mini;
        if (!ClipButton.IsEnabled)
            ClipButton.ToolTip = "У этого трека нет клипа";
    }

    /// <summary>Узкий или широкий вид: зависит от того, сколько места нашлось на панели.</summary>
    public void SetWidthDip(double widthDip) => SetCompact(widthDip < InlineSecondaryMinWidthDip);

    public void ApplyInk(Color ink)
    {
        SolidColorBrush Tint(byte alpha) => new(Color.FromArgb(alpha, ink.R, ink.G, ink.B));
        Resources["Fg"] = new SolidColorBrush(ink);
        Resources["FgSubtle"] = Tint(0xB3);
        Resources["Block"] = Tint(0x12);
        Resources["BlockHover"] = Tint(0x1C);
        Resources["Hover"] = Tint(0x1F);
        Resources["Pressed"] = Tint(0x12);
        Resources["CoverBack"] = Tint(0x33);
        Apply(_state);
    }

    /// <summary>Вид блоков по выбранной теме.</summary>
    public void ApplyBlockLook(BlockLook look)
    {
        Resources["Block"] = look.Block;
        Resources["BlockHover"] = look.BlockHover;
        var theme = look.Theme;
        var radius = new CornerRadius(theme.Radius);
        var edge = new Thickness(look.Edge is null ? 0 : 1);
        foreach (var block in new[] { Info, ControlsBlock })
        {
            block.CornerRadius = radius;
            block.BorderThickness = edge;
            block.BorderBrush = look.Edge;
        }
        CoverBackBlock.CornerRadius = new CornerRadius(theme.CoverRadius);
        CoverImageBlock.CornerRadius = new CornerRadius(theme.CoverRadius);
        ControlsBlock.Padding = new Thickness(theme.ContentInset, 0, theme.ContentInset, 0);
        TextPanel.Margin = new Thickness(0, 0, theme.ContentInset * 2, 0);
    }

    /// <summary>Тот же цвет блока, что у виджета: полоски оформлены так же.</summary>
    public Brush BlockBrush => (Brush)Resources["Block"];

    public Brush BlockHoverBrush => (Brush)Resources["BlockHover"];

    private void SetCompact(bool compact)
    {
        if (compact == _compact)
            return;
        _compact = compact;
        if (Secondary.Parent is Panel parent)
            parent.Children.Remove(Secondary);
        if (compact)
        {
            // Поверх названия, ровно по центру всего блока (обе колонки: обложка и текст); видны при наведении.
            Grid.SetColumn(Secondary, 0);
            Grid.SetColumnSpan(Secondary, 2);
            Secondary.HorizontalAlignment = HorizontalAlignment.Center;
            InfoGrid.Children.Add(Secondary);
            Secondary.Visibility = Visibility.Hidden;
            Secondary.Opacity = 0;
        }
        else
        {
            Grid.SetColumnSpan(Secondary, 1);
            Secondary.HorizontalAlignment = HorizontalAlignment.Left;
            ControlsPanel.Children.Insert(0, Secondary);
            Secondary.BeginAnimation(OpacityProperty, null);
            Secondary.Visibility = Visibility.Visible;
            Secondary.Opacity = 1;
        }
        TextPanel.BeginAnimation(OpacityProperty, null);
        TextPanel.Opacity = 1;
        Cover.BeginAnimation(OpacityProperty, null);
        Cover.Opacity = 1;
    }

    private void OnInfoMouseEnter(object sender, MouseEventArgs e)
    {
        if (_compact != true)
            return;
        Secondary.Visibility = Visibility.Visible;
        Animate(Secondary, 1);
        Animate(TextPanel, 0);
        Animate(Cover, 0);
    }

    private void OnInfoMouseLeave(object sender, MouseEventArgs e)
    {
        if (_compact != true)
            return;
        Animate(Secondary, 0, () =>
        {
            if (_compact == true && !Info.IsMouseOver)
                Secondary.Visibility = Visibility.Hidden;
        });
        Animate(TextPanel, 1);
        Animate(Cover, 1);
    }

    private static void Animate(UIElement element, double to, Action? done = null)
    {
        var animation = new DoubleAnimation(to, Fade) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        if (done is not null)
            animation.Completed += (_, _) => done();
        element.BeginAnimation(OpacityProperty, animation);
    }

    private void ShowPlaying(bool playing)
    {
        PlayPauseButton.Content = FindResource(playing ? "Icon.Pause" : "Icon.PlayArrow");
        PlayPauseButton.ToolTip = playing ? "Пауза" : "Играть";
    }

    private void SetCover(string url)
    {
        if (url == _coverUrl)
            return;
        _coverUrl = url;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            CoverBrush.ImageSource = null;
            CoverIsMonochrome = false;
            CoverColorsChanged?.Invoke([]);
            return;
        }
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = uri;
        image.DecodePixelWidth = CoverDecodePixels;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.DownloadFailed += (_, e) => Log.Warn($"Обложка не загрузилась: {e.ErrorException.Message}");
        CoverBrush.ImageSource = image;
        if (image.IsDownloading)
            image.DownloadCompleted += (_, _) => ReportCoverColors(image, url);
        else
            ReportCoverColors(image, url);
    }

    /// <summary>Яркие цвета загруженной обложки — для полосок «Из обложки».</summary>
    public event Action<IReadOnlyList<Rgb>>? CoverColorsChanged;

    /// <summary>Последняя загруженная обложка чёрно-белая.</summary>
    public bool CoverIsMonochrome { get; private set; }

    private void ReportCoverColors(BitmapSource image, string url)
    {
        if (url != _coverUrl)
            return; // пока качалась, песня уже сменилась
        var bgra = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
        bgra.CopyPixels(pixels, bgra.PixelWidth * 4, 0);
        CoverIsMonochrome = CoverColors.IsMonochrome(pixels);
        CoverColorsChanged?.Invoke(CoverColors.Pick(pixels));
    }

    private void OnInfoClick(object sender, MouseButtonEventArgs e) => _actions.ToggleFlyout();

    // Колесо мыши над виджетом: громкость по 5 делений ползунка сайта.
    private async void OnWheel(object sender, MouseWheelEventArgs e)
    {
        const int step = 5;
        var volume = Math.Clamp(_state.Volume + (e.Delta > 0 ? step : -step), 0, 100);
        _state = _state with { Volume = volume };
        await Run(p => p.SetVolumeAsync(volume));
    }

    private void OnRightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        _actions.ShowMenu();
    }

    private async void OnPrevious(object sender, RoutedEventArgs e) => await Run(p => p.PreviousAsync());

    private async void OnNext(object sender, RoutedEventArgs e) => await Run(p => p.NextAsync());

    private async void OnPlayPause(object sender, RoutedEventArgs e)
    {
        // Значок меняется сразу, не дожидаясь ответа страницы; её сообщение потом подтвердит или поправит.
        if (_state.HasTrack)
            ShowPlaying(!_state.Playing);
        await Run(p => p.PlayPauseAsync());
    }

    private async void OnMix(object sender, RoutedEventArgs e) => await Run(p => p.ToggleMixAsync());

    private async void OnLike(object sender, RoutedEventArgs e) => await Run(p => p.LikeAsync());

    private async void OnDislike(object sender, RoutedEventArgs e) => await Run(p => p.DislikeAsync());

    private async void OnClip(object sender, RoutedEventArgs e) => await _actions.ToggleMini();

    private void OnHistory(object sender, RoutedEventArgs e) => _actions.ToggleHistory();

    private async Task Run(Func<PlayerBridge, Task<bool>> command)
    {
        if (_player is not null)
            await command(_player);
    }
}
