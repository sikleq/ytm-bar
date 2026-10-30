using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YtmBar.Core;
using YtmBar.Player;

namespace YtmBar.Shell;

/// <summary>Что всплывающее окно просит сделать у приложения.</summary>
public sealed record FlyoutActions(Action OpenMainWindow, Func<Task> ToggleMini, Func<Task> Undo);

/// <summary>
/// Всплывающее окно плеера над виджетом: перемотка, громкость, повтор, фильтры микса.
/// Закрывается кликом мимо, если не закреплено булавкой; перетаскивается за пустые места, место запоминается.
/// </summary>
public partial class FlyoutWindow : Window
{
    private const double GapDip = 4;
    private const int CoverDecodePixels = 128;
    private const int WheelVolumeStep = 5;
    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x00000080;
    private static readonly TimeSpan VolumeThrottle = TimeSpan.FromMilliseconds(60);
    // Клик по виджету сразу после закрытия кликом мимо не должен открыть окно снова.
    private static readonly TimeSpan ReopenGuard = TimeSpan.FromMilliseconds(300);

    private readonly FlyoutActions _actions;
    private readonly SettingsService _settings;
    private readonly DispatcherTimer _volumeTimer;
    private PlayerBridge? _player;
    private PlayerState _state = PlayerState.Empty;
    private string _coverUrl = "";
    private string _chipsKey = "";
    private bool _updating;
    private bool _seeking;
    private int? _pendingVolume;
    private DateTime _hiddenAt = DateTime.MinValue;
    private bool _closing;

    public FlyoutWindow(FlyoutActions actions, SettingsService settings)
    {
        InitializeComponent();
        _actions = actions;
        _settings = settings;
        _volumeTimer = new DispatcherTimer { Interval = VolumeThrottle };
        _volumeTimer.Tick += async (_, _) => await FlushVolumeAsync();
        Deactivated += (_, _) =>
        {
            if (!_settings.Current.FlyoutPinned && !VolumePopup.IsOpen)
                AnimateHide();
        };
        PreviewKeyDown += async (_, e) =>
        {
            if (e.Key == Key.Escape)
                AnimateHide();
            // Ctrl+Z: отменить последний лайк/дизлайк (Key.Z — физическая клавиша, работает и в русской раскладке).
            else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                await _actions.Undo();
            }
        };
        // Окно-инструмент: не попадает в Alt+Tab.
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            Native.SetWindowLongPtr(hwnd, GwlExStyle, (IntPtr)((long)Native.GetWindowLongPtr(hwnd, GwlExStyle) | WsExToolWindow));
        };
        ToolTipService.SetShowOnDisabled(ClipButton, true);
        ShowPin();
    }

    public void Attach(PlayerBridge player)
    {
        _player = player;
        player.StateChanged += (_, state) => Apply(state);
        Apply(player.State);
    }

    /// <summary>Показать над виджетом или спрятать, если уже открыто.</summary>
    internal void Toggle(PixelRect widget, PixelRect workArea)
    {
        if (IsVisible)
        {
            AnimateHide();
            return;
        }
        if (DateTime.UtcNow - _hiddenAt < ReopenGuard)
            return;
        ShowAbove(widget, workArea);
    }

    private void ShowAbove(PixelRect widget, PixelRect workArea)
    {
        // Сначала показываем прозрачным, чтобы узнать высоту, потом ставим над виджетом в пикселях экрана.
        Opacity = 0;
        Show();
        UpdateLayout();
        var hwnd = new WindowInteropHelper(this).Handle;
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var w = (int)(ActualWidth * scale);
        var h = (int)(ActualHeight * scale);
        var left = Math.Clamp((widget.Left + widget.Right) / 2 - w / 2, workArea.Left, workArea.Right - w);
        var top = widget.Top - h - (int)(GapDip * scale);
        var place = new PixelRect(left, top, w, h);
        // Туда, куда окно перетащили в прошлый раз, если это место ещё на экране.
        if (_settings.Current is { FlyoutLeft: { } savedLeft, FlyoutTop: { } savedTop })
        {
            var screens = System.Windows.Forms.Screen.AllScreens
                .Select(s => new PixelRect(s.WorkingArea.Left, s.WorkingArea.Top, s.WorkingArea.Width, s.WorkingArea.Height));
            place = MiniPlacement.VisibleOr(place with { Left = savedLeft, Top = savedTop }, place, screens);
        }
        Native.SetWindowPos(hwnd, new IntPtr(-1), place.Left, place.Top, w, h, Native.SwpShowWindow);
        Activate();
        AnimateShow();
    }

    // Перетаскивание за пустые места карточки; кнопки и ползунки работают как обычно.
    private void OnCardMouseDown(object sender, MouseButtonEventArgs e)
    {
        for (var d = e.OriginalSource as DependencyObject; d is not null && d != Card; d = VisualTreeHelper.GetParent(d))
        {
            if (d is ButtonBase or Slider)
                return;
        }
        var hwnd = new WindowInteropHelper(this).Handle;
        Native.GetWindowRect(hwnd, out var before);
        DragMove();
        // Простой клик без сдвига место не запоминает.
        if (Native.GetWindowRect(hwnd, out var r) && (r.Left != before.Left || r.Top != before.Top))
            _settings.SaveQuietly(s => s with { FlyoutLeft = r.Left, FlyoutTop = r.Top });
    }

    private void OnPin(object sender, RoutedEventArgs e)
    {
        _settings.SaveQuietly(s => s with { FlyoutPinned = !s.FlyoutPinned });
        ShowPin();
    }

    private void ShowPin()
    {
        var pinned = _settings.Current.FlyoutPinned;
        PinButton.Content = FindResource(pinned ? "Icon.KeepFilled" : "Icon.Keep");
        PinButton.Foreground = (Brush)FindResource(pinned ? "Active" : "Fg");
        PinButton.ToolTip = pinned ? "Открепить: закрывать при клике мимо" : "Закрепить: не закрывать при клике мимо";
    }

    private void AnimateShow()
    {
        _closing = false;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        Slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
    }

    private void AnimateHide()
    {
        if (!IsVisible || _closing)
            return;
        _closing = true;
        _hiddenAt = DateTime.UtcNow;
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease };
        fade.Completed += (_, _) =>
        {
            if (!_closing)
                return;
            Hide();
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
        };
        BeginAnimation(OpacityProperty, fade);
        Slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(6, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease });
    }

    public void ApplyInk(bool light)
    {
        var ink = light ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White;
        SolidColorBrush Tint(byte alpha) => new(Color.FromArgb(alpha, ink.R, ink.G, ink.B));
        Resources["Fg"] = new SolidColorBrush(ink);
        Resources["FgSubtle"] = Tint(0xA6);
        Resources["Block"] = Tint(0x14);
        Resources["BlockHover"] = Tint(0x1F);
        Resources["Hover"] = Tint(0x1F);
        Resources["Pressed"] = Tint(0x12);
        Resources["Track"] = Tint(0x33);
        Resources["Edge"] = Tint(0x26);
        Resources["OnAccent"] = new SolidColorBrush(light ? Colors.White : Color.FromRgb(0x14, 0x14, 0x14));
        Resources["Surface"] = new SolidColorBrush(light ? Color.FromArgb(0xF2, 0xF3, 0xF3, 0xF3) : Color.FromArgb(0xF2, 0x1C, 0x1C, 0x1C));
    }

    private void Apply(PlayerState state)
    {
        _state = state;
        _updating = true;
        try
        {
            TitleText.Text = state.Title;
            ArtistText.Text = state.Artist;
            SetCover(state.Artwork);
            PositionText.Text = TimeText.Format(state.Position);
            DurationText.Text = TimeText.Format(state.Duration);
            SeekSlider.Maximum = Math.Max(1, state.Duration);
            if (!_seeking)
                SeekSlider.Value = Math.Min(state.Position, SeekSlider.Maximum);
            if (_pendingVolume is null && !VolumeSlider.IsMouseCaptureWithin)
                VolumeSlider.Value = state.Muted ? 0 : state.Volume;

            PlayPauseButton.Content = FindResource(state.Playing ? "Icon.Pause" : "Icon.PlayArrow");
            PlayPauseButton.ToolTip = state.Playing ? "Пауза" : "Играть";
            LikeButton.Content = FindResource(state.Like == LikeStatus.Like ? "Icon.ThumbUpFilled" : "Icon.ThumbUp");
            LikeButton.ToolTip = state.Like == LikeStatus.Like ? "Убрать отметку «Нравится»" : "Нравится";
            DislikeButton.Content = FindResource(state.Like == LikeStatus.Dislike ? "Icon.ThumbDownFilled" : "Icon.ThumbDown");
            DislikeButton.ToolTip = state.Like == LikeStatus.Dislike ? "Убрать отметку «Не нравится»" : "Не нравится";
            RepeatButton.Content = FindResource(state.Repeat == RepeatMode.One ? "Icon.RepeatOne" : "Icon.Repeat");
            RepeatButton.Foreground = (Brush)FindResource(state.Repeat == RepeatMode.None ? "Fg" : "Active");
            RepeatButton.ToolTip = state.Repeat switch
            {
                RepeatMode.All => "Повтор очереди (дальше: повтор трека)",
                RepeatMode.One => "Повтор трека (дальше: без повтора)",
                _ => "Без повтора (дальше: повтор очереди)",
            };
            var volumeIcon = FindResource(state.Muted || state.Volume == 0 ? "Icon.VolumeOff"
                : state.Volume < 50 ? "Icon.VolumeDown" : "Icon.VolumeUp");
            MuteButton.Content = volumeIcon;
            MuteButton.ToolTip = state.Muted ? "Включить звук" : "Выключить звук";
            VolumeButton.Content = volumeIcon;
            VolumeButton.ToolTip = state.Muted ? "Звук выключен" : $"Громкость {state.Volume}%";
            VolumeText.Text = state.Muted ? "выкл" : $"{state.Volume}%";
            MixButton.Foreground = (Brush)FindResource(state.MixActive ? "Active" : "Fg");
            MixButton.ToolTip = state.MixActive ? "Выключить микс" : "Включить микс по этой песне";
            ClipButton.Content = FindResource(state.Mini ? "Icon.SmartDisplayFilled" : "Icon.SmartDisplay");
            ClipButton.IsEnabled = state.HasVideo || state.Mini;
            ClipButton.ToolTip = !ClipButton.IsEnabled ? "У этого трека нет клипа"
                : state.Mini ? "Скрыть клип" : "Показать клип над панелью";
            SetChips(state.MixChips);
        }
        finally
        {
            _updating = false;
        }
    }

    // Кнопки фильтров пересобираются только когда набор или выбор изменился.
    private void SetChips(IReadOnlyList<MixChip> chips)
    {
        var key = string.Join("|", chips.Select(c => (c.Selected ? "*" : "") + c.Text));
        if (key == _chipsKey)
            return;
        _chipsKey = key;
        Chips.Items.Clear();
        for (var i = 0; i < chips.Count; i++)
        {
            var index = i;
            var chip = new ToggleButton
            {
                Content = chips[i].Text,
                IsChecked = chips[i].Selected,
                Style = (Style)FindResource("Chip"),
            };
            chip.Click += async (_, _) => await Run(p => p.SelectChipAsync(index));
            Chips.Items.Add(chip);
        }
        Chips.Visibility = chips.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetCover(string url)
    {
        if (url == _coverUrl)
            return;
        _coverUrl = url;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            CoverBrush.ImageSource = null;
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
    }

    private void OnSeekDragStarted(object sender, DragStartedEventArgs e) => _seeking = true;

    private async void OnSeekDragCompleted(object sender, DragCompletedEventArgs e)
    {
        _seeking = false;
        await Run(p => p.SeekAsync((int)SeekSlider.Value));
    }

    // Клик по полоске (без перетаскивания ручки) тоже перематывает.
    private async void OnSeekValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        PositionText.Text = TimeText.Format((int)e.NewValue);
        if (_updating || _seeking)
            return;
        await Run(p => p.SeekAsync((int)e.NewValue));
    }

    private void OnVolumeButton(object sender, RoutedEventArgs e) => VolumePopup.IsOpen = !VolumePopup.IsOpen;

    // Колесо над кнопкой громкости или над ползунком: по 5 делений.
    private void OnVolumeWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        var volume = Math.Clamp((_pendingVolume ?? _state.Volume) + (e.Delta > 0 ? WheelVolumeStep : -WheelVolumeStep), 0, 100);
        _updating = true;
        VolumeSlider.Value = volume;
        _updating = false;
        VolumeText.Text = $"{volume}%";
        QueueVolume(volume);
    }

    private void OnVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating)
            return;
        VolumeText.Text = $"{(int)Math.Round(e.NewValue)}%";
        QueueVolume((int)Math.Round(e.NewValue));
    }

    private void QueueVolume(int volume)
    {
        _pendingVolume = volume;
        if (!_volumeTimer.IsEnabled)
            _volumeTimer.Start();
    }

    private async Task FlushVolumeAsync()
    {
        _volumeTimer.Stop();
        if (_pendingVolume is not { } volume)
            return;
        _pendingVolume = null;
        await Run(p => p.SetVolumeAsync(volume));
    }

    private async void OnPlayPause(object sender, RoutedEventArgs e)
    {
        // Значок меняется сразу; сообщение страницы потом подтвердит или поправит.
        if (_state.HasTrack)
            PlayPauseButton.Content = FindResource(_state.Playing ? "Icon.PlayArrow" : "Icon.Pause");
        await Run(p => p.PlayPauseAsync());
    }

    private async void OnPrevious(object sender, RoutedEventArgs e) => await Run(p => p.PreviousAsync());

    private async void OnNext(object sender, RoutedEventArgs e) => await Run(p => p.NextAsync());

    private async void OnShuffle(object sender, RoutedEventArgs e) => await Run(p => p.ShuffleAsync());

    private async void OnRepeat(object sender, RoutedEventArgs e) => await Run(p => p.CycleRepeatAsync());

    private async void OnMute(object sender, RoutedEventArgs e) => await Run(p => p.ToggleMuteAsync());

    private async void OnLike(object sender, RoutedEventArgs e) => await Run(p => p.LikeAsync());

    private async void OnDislike(object sender, RoutedEventArgs e) => await Run(p => p.DislikeAsync());

    private async void OnMix(object sender, RoutedEventArgs e) => await Run(p => p.ToggleMixAsync());

    private async void OnClip(object sender, RoutedEventArgs e)
    {
        AnimateHide();
        await _actions.ToggleMini();
    }

    private void OnOpenApp(object sender, RoutedEventArgs e)
    {
        AnimateHide();
        _actions.OpenMainWindow();
    }

    private async Task Run(Func<PlayerBridge, Task<bool>> command)
    {
        if (_player is not null)
            await command(_player);
    }
}
