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
    // Новое название ждёт свою обложку, чтобы песня менялась одним кадром. Дольше не ждём: на медленной сети название важнее.
    private static readonly TimeSpan CoverWait = TimeSpan.FromMilliseconds(300);
    private static readonly Duration Fade = new(TimeSpan.FromMilliseconds(120));

    private readonly WidgetActions _actions;
    private static readonly Duration ProgressGlide = TimeSpan.FromSeconds(1);
    private const double ProgressMaxGlide = 0.05;
    private const int ProgressFramesPerSecond = 15;
    private double _blockRadius;
    private PlayerBridge? _player;
    private PlayerState _state = PlayerState.Empty;
    private string _coverUrl = "";
    private bool _coverLoading;
    private readonly System.Windows.Threading.DispatcherTimer _coverWait = new() { Interval = CoverWait };
    private bool? _compact;

    public TaskbarWidget(WidgetActions actions)
    {
        InitializeComponent();
        _actions = actions;
        _coverWait.Tick += (_, _) => CoverSettled();
        HoldSeekButton.Attach(PreviousButton, -1, () => _state, position => Run(p => p.SeekAsync(position)));
        HoldSeekButton.Attach(NextButton, 1, () => _state, position => Run(p => p.SeekAsync(position)));
        // Подсказка показывается и у неактивной кнопки клипа, чтобы было понятно, почему она серая.
        ToolTipService.SetShowOnDisabled(ClipButton, true);
        SetCompact(true);
        Apply(_state);
    }

    public void Attach(PlayerBridge player) => _player = player;

    public void Apply(PlayerState state)
    {
        _state = state;
        ShowPlaying(state.Playing);
        ShowProgress(state);
        UpdateMarquee();
        SetCover(state.Artwork);
        if (!_coverLoading)
            ShowTexts();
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

    private void ShowTexts()
    {
        TitleText.Text = _state.WidgetTitle;
        ArtistText.Text = _state.WidgetSubtitle;
    }

    private void CoverSettled()
    {
        _coverWait.Stop();
        _coverLoading = false;
        ShowTexts();
    }

    /// <summary>Узкий или широкий вид: зависит от того, сколько места нашлось на панели.</summary>
    public void SetWidthDip(double widthDip) => SetCompact(widthDip < InlineSecondaryMinWidthDip);

    public void ApplyInk(Color ink)
    {
        SolidColorBrush Tint(byte alpha) => new(Color.FromArgb(alpha, ink.R, ink.G, ink.B));
        Resources["Fg"] = new SolidColorBrush(ink);
        Resources["FgSubtle"] = Tint(0xB3);
        Resources["Hover"] = Tint(0x1F);
        Resources["Pressed"] = Tint(0x12);
        Resources["CoverBack"] = Tint(0x33);
        Apply(_state);
    }

    protected override void Release()
    {
        _coverWait.Stop();
        TitleText.Stop();
        ArtistText.Stop();
        ProgressScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
    }

    // Позиция приходит раз в секунду: линия доезжает до неё плавно. Перемотка и новая песня ставят сразу.
    private void ShowProgress(PlayerState state)
    {
        var to = SeekPosition.Fraction(state.Position, state.Duration);
        var from = ProgressScale.ScaleX;
        if (state.Playing && to >= from && to - from < ProgressMaxGlide)
        {
            var glide = new DoubleAnimation(to, ProgressGlide);
            Timeline.SetDesiredFrameRate(glide, ProgressFramesPerSecond);
            ProgressScale.BeginAnimation(ScaleTransform.ScaleXProperty, glide);
            return;
        }
        ProgressScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        ProgressScale.ScaleX = to;
    }

    private void ClipProgress()
    {
        ProgressLayer.Clip = new RectangleGeometry(new Rect(0, 0, ProgressLayer.ActualWidth, ProgressLayer.ActualHeight), _blockRadius, _blockRadius);
    }

    /// <summary>Вид блоков по выбранной теме.</summary>
    public void ApplyBlockLook(BlockLook look)
    {
        Resources["Block"] = look.Block;
        Resources["BlockHover"] = look.BlockHover;
        var theme = look.Theme;
        var radius = new CornerRadius(theme.Radius);
        _blockRadius = theme.Radius;
        ClipProgress();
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
        UpdateMarquee();
    }

    // Название бежит, пока играет музыка и его видно: в узком виде при наведении его заменяют кнопки.
    private void UpdateMarquee()
    {
        var running = _state.Playing && !(_compact == true && Info.IsMouseOver);
        TitleText.Running = running;
        ArtistText.Running = running;
    }

    private void OnInfoMouseEnter(object sender, MouseEventArgs e)
    {
        UpdateMarquee();
        if (_compact != true)
            return;
        Secondary.Visibility = Visibility.Visible;
        Animate(Secondary, 1);
        Animate(TextPanel, 0);
        Animate(Cover, 0);
    }

    private void OnInfoMouseLeave(object sender, MouseEventArgs e)
    {
        UpdateMarquee();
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
            CoverSettled();
            return;
        }
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = uri;
        image.DecodePixelWidth = CoverDecodePixels;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.DownloadFailed += (_, e) =>
        {
            Log.Warn($"Обложка не загрузилась: {e.ErrorException.Message}");
            if (url == _coverUrl)
                CoverSettled();
        };
        // Старая обложка остаётся, пока новая не загрузится: иначе блок на миг пустел. При смене песни это случалось до трёх
        // раз: обложка из очереди, затем обложка самой песни (01.11.2026).
        if (image.IsDownloading)
        {
            _coverLoading = true;
            // Часы не перезапускаются: при частых переключениях название всё равно обновляется.
            if (!_coverWait.IsEnabled)
                _coverWait.Start();
            image.DownloadCompleted += (_, _) => ShowCover(image, url);
        }
        else
        {
            ShowCover(image, url);
        }
    }

    private void ShowCover(BitmapSource image, string url)
    {
        if (url != _coverUrl)
            return; // пока качалась, песня уже сменилась
        CoverBrush.ImageSource = image;
        ReportCoverColors(image);
        CoverSettled();
    }

    /// <summary>Яркие цвета загруженной обложки — для полосок «Из обложки».</summary>
    public event Action<IReadOnlyList<Rgb>>? CoverColorsChanged;

    private string _colorsReportedFor = "";
    private IReadOnlyList<Rgb> _reportedPalette = [];

    /// <summary>Последняя загруженная обложка чёрно-белая.</summary>
    public bool CoverIsMonochrome { get; private set; }

    private void ReportCoverColors(BitmapSource image)
    {
        var bgra = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        // Показан только квадрат из середины: края кадра видеоверсии цвет давать не должны.
        var side = Math.Min(bgra.PixelWidth, bgra.PixelHeight);
        var visible = new Int32Rect((bgra.PixelWidth - side) / 2, (bgra.PixelHeight - side) / 2, side, side);
        var pixels = new byte[side * side * 4];
        bgra.CopyPixels(visible, pixels, side * 4, 0);
        var palette = CoverColors.Palette(pixels);
        // Цветов не нашлось: обложка загружена, но вся серая. Прошлый цвет на ней выглядел бы ошибкой.
        var monochrome = palette.Count == 0 || CoverColors.IsMonochrome(pixels);
        // Обложка из очереди и обложка самой песни обычно одна картинка в разных размерах: цвет не должен дёрнуться второй раз.
        // Но у песни первой бывает и другая картинка, серая заглушка или кадр видео: тогда цвет обязан смениться.
        if (_state.VideoId.Length > 0 && _state.VideoId == _colorsReportedFor && monochrome == CoverIsMonochrome
            && CoverColors.LookAlike(palette, _reportedPalette))
            return;
        _colorsReportedFor = _state.VideoId;
        _reportedPalette = palette;
        CoverIsMonochrome = monochrome;
        CoverColorsChanged?.Invoke(palette);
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

    private void OnCopyLink(object sender, RoutedEventArgs e) => TrackLink.Copy(CopyButton, _state.VideoId);

    private async Task Run(Func<PlayerBridge, Task<bool>> command)
    {
        if (_player is not null)
            await command(_player);
    }
}
