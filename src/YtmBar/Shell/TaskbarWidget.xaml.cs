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
    // В узком виде кнопки встают рядом с обложкой, а не поверх неё, и чуть уже обычных.
    private const double InlineButtonWidthDip = 24;
    private const double InlineSeparatorDip = 7;
    private const int CoverDecodePixels = 64;
    // Новое название ждёт свою обложку, чтобы песня менялась одним кадром. Дольше не ждём: на медленной сети название важнее.
    private static readonly TimeSpan CoverWait = TimeSpan.FromMilliseconds(300);
    private static readonly Duration Fade = new(TimeSpan.FromMilliseconds(120));

    private readonly WidgetActions _actions;
    private static readonly Duration ProgressGlide = TimeSpan.FromSeconds(1);
    private const double ProgressMaxGlide = 0.05;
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
        InfoGrid.SizeChanged += (_, _) => FitInlineButtons();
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
        // Ширина строк известна только после раскладки.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, UpdateShadeWidth);
    }

    private void CoverSettled()
    {
        _coverWait.Stop();
        _coverLoading = false;
        ShowTexts();
    }

    /// <summary>Узкий или широкий вид: зависит от того, сколько места нашлось на панели.</summary>
    public void SetWidthDip(double widthDip) => SetCompact(widthDip < InlineSecondaryMinWidthDip);

    /// <summary>Узкий вид: вторые кнопки поверх названия при наведении (для рисунка в настройках).</summary>
    public bool IsCompact => _compact != false;

    public void ApplyInk(Color ink)
    {
        SolidColorBrush Tint(byte alpha) => new(Color.FromArgb(alpha, ink.R, ink.G, ink.B));
        Resources["Fg"] = new SolidColorBrush(ink);
        Resources["FgSubtle"] = Tint(WidgetShade.ArtistAlpha);
        Resources["Hover"] = Tint(0x1F);
        Resources["Pressed"] = Tint(0x12);
        Resources["CoverBack"] = Tint(0x33);
        Resources["Active"] = new SolidColorBrush(PopupInk.Accent(light: ink.R < 0x80));
        Apply(_state);
    }

    protected override void Release()
    {
        _coverWait.Stop();
        TitleText.Stop();
        ArtistText.Stop();
        Progress.BeginAnimation(SongProgress.FractionProperty, null);
    }

    // Позиция приходит раз в секунду: линия доезжает до неё плавно. Перемотка и новая песня ставят сразу.
    private void ShowProgress(PlayerState state)
    {
        // Пока тянут линию и сразу после перемотки старая позиция с сайта не должна отбрасывать её назад.
        if (_seeking || DateTime.UtcNow < _seekHeldUntil)
            return;
        var to = SeekPosition.Fraction(state.Position, state.Duration);
        var from = Progress.Fraction;
        if (state.Playing && to >= from && to - from < ProgressMaxGlide)
        {
            var glide = new DoubleAnimation(to, ProgressGlide);
            var pixels = Progress.Line.Width * VisualTreeHelper.GetDpi(this).DpiScaleX;
            Timeline.SetDesiredFrameRate(glide, SeekPosition.GlideFrames(to - from, pixels));
            Progress.BeginAnimation(SongProgress.FractionProperty, glide);
            return;
        }
        Progress.BeginAnimation(SongProgress.FractionProperty, null);
        Progress.Fraction = to;
    }

    /// <summary>Вид блоков по выбранной теме.</summary>
    public void ApplyBlockLook(BlockLook look)
    {
        Resources["Block"] = look.Block;
        Resources["BlockHover"] = look.BlockHover;
        var theme = look.Theme;
        var radius = new CornerRadius(theme.Radius);
        var edge = new Thickness(look.Edge is null ? 0 : 1);
        ShowProgressLook(look, edge.Left);
        foreach (var block in new[] { Info, ControlsBlock })
        {
            // Свой размер у каждого блока: лава под стеклом не растягивается (BlockLook.ForAspect).
            look.Fit(block, (fill, hover) =>
            {
                block.Resources["Block"] = fill;
                block.Resources["BlockHover"] = hover;
            });
            block.CornerRadius = radius;
            block.BorderThickness = edge;
            block.BorderBrush = look.Edge;
        }
        CoverBackBlock.CornerRadius = new CornerRadius(theme.CoverRadius);
        CoverImageBlock.CornerRadius = new CornerRadius(theme.CoverRadius);
        ControlsBlock.Padding = new Thickness(theme.ContentInset, 0, theme.ContentInset, 0);
        TextPanel.Margin = new Thickness(0, TextTopDip - edge.Top, theme.ContentInset * 2, 0);
    }

    /// <summary>Отступ текста от верха блока: снизу остаётся место для хода песни.</summary>
    public const double TextTopDip = 3;
    /// <summary>Где начинается название внутри блока: поле, обложка и зазор.</summary>
    public const double TextLeftDip = 45;

    private void UpdateShadeWidth() =>
        Progress.TextRight = TextLeftDip + Math.Max(TitleText.DesiredSize.Width, ArtistText.DesiredSize.Width);

    // Поле блока слева и справа (Info.Padding).
    private const double BlockPaddingDip = 4;

    // Под блоком лава — ход песни показывает она, цветом своего воска; нет лавы — полоска под текстом.
    private void ShowProgressLook(BlockLook look, double edge)
    {
        LavaColors? lamp = look.Lava is null ? null : LavaSurface.Widget.Colors;
        Progress.Show(lamp, look.Lava ?? 0, (Resources["Fg"] as SolidColorBrush)?.Color ?? Colors.White, look.Theme.Radius - edge, TextLeftDip);
        // Зона щелчка — ровно под линией: без лавы низ обложки остаётся за «открыть плеер».
        var gaps = Progress.Gaps;
        SeekStrip.Margin = new Thickness(gaps.Left - BlockPaddingDip, 0, gaps.Right - BlockPaddingDip, 0);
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
            // Поверх названия, по центру колонки текста; обложка остаётся видна и открывает плеер. Раньше кнопки закрывали
            // весь блок, и плеер открывался только щелчком в уголок.
            Grid.SetColumn(Secondary, 1);
            Grid.SetColumnSpan(Secondary, 1);
            Secondary.HorizontalAlignment = HorizontalAlignment.Center;
            InfoGrid.Children.Add(Secondary);
            Secondary.Visibility = Visibility.Hidden;
            Secondary.Opacity = 0;
        }
        else
        {
            Grid.SetColumn(Secondary, 0);
            Secondary.HorizontalAlignment = HorizontalAlignment.Left;
            ControlsPanel.Children.Insert(0, Secondary);
            Secondary.BeginAnimation(OpacityProperty, null);
            Secondary.Visibility = Visibility.Visible;
            Secondary.Opacity = 1;
        }
        TextPanel.BeginAnimation(OpacityProperty, null);
        TextPanel.Opacity = 1;
        ApplyInlineWidths();
        FitInlineButtons();
        UpdateMarquee();
    }

    private void ApplyInlineWidths()
    {
        foreach (var button in ButtonsById().Values)
        {
            if (_compact == true && ReferenceEquals(button.Parent, Secondary))
                button.Width = InlineButtonWidthDip;
            else
                button.ClearValue(WidthProperty);
        }
    }

    private Dictionary<string, Button> ButtonsById() => new()
    {
        [WidgetButtons.Like] = LikeButton,
        [WidgetButtons.Mix] = MixButton,
        [WidgetButtons.Clip] = ClipButton,
        [WidgetButtons.Copy] = CopyButton,
        [WidgetButtons.History] = HistoryButton,
        [WidgetButtons.Dislike] = DislikeButton,
        [WidgetButtons.Previous] = PreviousButton,
        [WidgetButtons.Play] = PlayPauseButton,
        [WidgetButtons.Next] = NextButton,
    };

    private string? _buttonsText;

    /// <summary>Какие кнопки где стоят: из редактора во вкладке настроек.</summary>
    public void ApplyButtons(ButtonLayout layout)
    {
        var text = layout.Format();
        if (text == _buttonsText)
            return;
        _buttonsText = text;
        var buttons = ButtonsById();
        foreach (var button in buttons.Values)
            if (button.Parent is Panel panel)
                panel.Children.Remove(button);
        Secondary.Children.Clear();
        foreach (var id in layout.In(WidgetButtons.HoverZone))
            Secondary.Children.Add(id == ButtonLayout.Separator ? NewSeparator() : buttons[id]);
        ControlsPanel.Children.Clear();
        if (_compact == false)
            ControlsPanel.Children.Add(Secondary);
        foreach (var id in layout.In(WidgetButtons.MainZone))
            ControlsPanel.Children.Add(id == ButtonLayout.Separator ? NewSeparator() : buttons[id]);
        // Все кнопки убраны из блока кнопок: пустой блок не нужен.
        ControlsBlock.Visibility = ControlsPanel.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ApplyInlineWidths();
        FitInlineButtons();
    }

    private Border NewSeparator()
    {
        var separator = new Border { Width = 1, Height = 14, Margin = new Thickness(3, 0, 3, 0), Opacity = 0.45 };
        separator.SetResourceReference(Border.BackgroundProperty, "FgSubtle");
        return separator;
    }

    // Узкий виджет: если все кнопки рядом с обложкой не помещаются, прячутся «Скопировать ссылку» и «История»
    // (обе есть и в других местах: всплывающее окно плеера, меню по правому щелчку).
    private void FitInlineButtons()
    {
        var room = InfoGrid.ActualWidth - Cover.ActualWidth - Cover.Margin.Right;
        var buttons = Secondary.Children.OfType<Button>().Count();
        var separators = Secondary.Children.Count - buttons;
        var needed = buttons * InlineButtonWidthDip + separators * InlineSeparatorDip;
        var hide = _compact == true && room > 0 && needed > room;
        foreach (var button in new[] { CopyButton, HistoryButton })
            button.Visibility = hide && ReferenceEquals(button.Parent, Secondary) ? Visibility.Collapsed : Visibility.Visible;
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
        // Все кнопки «при наведении» убраны: название остаётся на месте.
        if (_compact != true || Secondary.Children.Count == 0)
            return;
        Secondary.Visibility = Visibility.Visible;
        Animate(Secondary, 1);
        Animate(TextPanel, 0);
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
    }

    private void OnCoverMouseEnter(object sender, MouseEventArgs e) => Animate(CoverOpen, 1);

    private void OnCoverMouseLeave(object sender, MouseEventArgs e) => Animate(CoverOpen, 0);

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

    // Перемотка по линии прогресса: щелчок или протягивание по нижнему краю блока.
    private static readonly TimeSpan SeekHold = TimeSpan.FromSeconds(1.5);
    private bool _seeking;
    private DateTime _seekHeldUntil;
    private ToolTip? _seekTip;

    private bool CanSeek => _state.HasTrack && _state.Duration > 0;

    private int SecondAt(MouseEventArgs e) =>
        SeekPosition.SecondAt(e.GetPosition(Progress).X - Progress.Line.Left, Progress.Line.Width, _state.Duration);

    private void OnSeekEnter(object sender, MouseEventArgs e)
    {
        if (!CanSeek)
            return;
        Progress.Hover = true;
        ShowSeekTip(e);
    }

    private void OnSeekLeave(object sender, MouseEventArgs e)
    {
        if (_seeking)
            return;
        Progress.Hover = false;
        if (_seekTip is not null)
            _seekTip.IsOpen = false;
        _seekTip = null;
    }

    private void OnSeekMove(object sender, MouseEventArgs e)
    {
        if (!CanSeek)
            return;
        if (!Progress.Hover)
            OnSeekEnter(sender, e);
        ShowSeekTip(e);
        if (_seeking)
            ShowSeekAt(SecondAt(e));
    }

    private void OnSeekDown(object sender, MouseButtonEventArgs e)
    {
        if (!CanSeek)
            return;
        e.Handled = true;
        _seeking = true;
        SeekStrip.CaptureMouse();
        ShowSeekAt(SecondAt(e));
    }

    private async void OnSeekUp(object sender, MouseButtonEventArgs e)
    {
        if (!_seeking)
            return;
        // Иначе отпускание дошло бы до блока и открыло всплывающее окно плеера.
        e.Handled = true;
        var second = SecondAt(e);
        _seeking = false;
        SeekStrip.ReleaseMouseCapture();
        ShowSeekAt(second);
        _seekHeldUntil = DateTime.UtcNow + SeekHold;
        if (!SeekStrip.IsMouseOver)
            OnSeekLeave(sender, e);
        _state = _state with { Position = second };
        await Run(p => p.SeekAsync(second));
    }

    private void OnSeekCaptureLost(object sender, MouseEventArgs e)
    {
        _seeking = false;
        if (!SeekStrip.IsMouseOver)
            OnSeekLeave(sender, e);
    }

    private void ShowSeekAt(int second)
    {
        Progress.BeginAnimation(SongProgress.FractionProperty, null);
        Progress.Fraction = SeekPosition.Fraction(second, _state.Duration);
    }

    // Время под курсором — над линией, едет вслед за мышью.
    private void ShowSeekTip(MouseEventArgs e)
    {
        var text = $"{TimeText.Format(SecondAt(e))} / {TimeText.Format(_state.Duration)}";
        _seekTip ??= new ToolTip
        {
            PlacementTarget = Progress,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Top,
            IsOpen = true,
        };
        _seekTip.Content = text;
        _seekTip.HorizontalOffset = e.GetPosition(Progress).X - Progress.ActualWidth / 2;
    }

    // Колесо мыши над виджетом: громкость на шаг из настроек.
    private async void OnWheel(object sender, MouseWheelEventArgs e)
    {
        var step = VolumePopupWindow.WheelStep;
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
