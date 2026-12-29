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
    private DateTime _seekHeldUntil;
    private static readonly TimeSpan SeekHold = TimeSpan.FromSeconds(1.5);
    private const double SeekThumbDip = 12;
    private const double ChipsWheelStep = 0.6;
    private const double ChipsFadeDip = 22;
    private const double ChipsDragDip = 4;
    private double _chipsTarget;
    private bool _chipsStepping;
    private double? _chipsPressX;
    private double _chipsPressOffset;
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
        SourceInitialized += (_, _) => Native.MakeToolWindow(new WindowInteropHelper(this).Handle);
        QuickTips.Attach(this);
        HoldSeekButton.Attach(PreviousButton, -1, () => _state, position => Run(p => p.SeekAsync(position)));
        HoldSeekButton.Attach(NextButton, 1, () => _state, position => Run(p => p.SeekAsync(position)));
        SizeChanged += (_, e) =>
        {
            if (e.HeightChanged && IsVisible)
                KeepBottomOnScreen(e.PreviousSize.Height, e.NewSize.Height);
        };
        ToolTipService.SetShowOnDisabled(ClipButton, true);
        ShowPin();
        ApplyLayout(settings.Current);
        settings.Changed += (_, s) => Dispatcher.BeginInvoke(() => ApplyLayout(s));
    }

    private string? _layoutText;
    private int _chipCount;
    private const double RowGap = 10;
    private const double BigCoverHeight = 200;
    private const double CoverSize = 56;

    // Ряды плеера — как их собрали в конструкторе во вкладке настроек: части берутся со «склада» (Parts) и раскладываются по рядам,
    // что не попало ни в один ряд, возвращается на склад.
    private void ApplyLayout(AppSettings settings)
    {
        var layout = FlyoutButtons.From(settings);
        var text = layout.Format();
        if (text == _layoutText)
            return;
        _layoutText = text;
        var parts = PartsById();
        foreach (var part in parts.Values)
        {
            if (part.Parent is Panel panel)
                panel.Children.Remove(part);
            RowPanel.SetStretch(part, false);
            RowPanel.SetInPill(part, false);
        }
        foreach (var row in Rows.Children.OfType<RowPanel>())
            row.Children.Clear();
        Rows.Children.Clear();
        foreach (var ids in layout.Zones.Where(z => z.Count > 0))
            Rows.Children.Add(BuildRow(ids, parts));
        foreach (var part in parts.Values.Where(p => p.Parent is null))
            Parts.Children.Add(part);
        ShowChipsRow();
    }

    private RowPanel BuildRow(IReadOnlyList<string> ids, Dictionary<string, FrameworkElement> parts)
    {
        var row = new RowPanel { Margin = new Thickness(0, Rows.Children.Count == 0 ? 0 : RowGap, 0, 0) };
        row.SetResourceReference(RowPanel.PillBrushProperty, "Block");
        var pill = FlyoutButtons.PillRange(ids);
        var bigCover = FlyoutButtons.IsBigCover(ids);
        for (var i = 0; i < ids.Count; i++)
        {
            var id = ids[i];
            FrameworkElement cell = id switch
            {
                ButtonLayout.Separator => NewSeparator(),
                ButtonLayout.Spacer => new Border { MinWidth = 8 },
                _ => parts[id],
            };
            RowPanel.SetStretch(cell, FlyoutButtons.Stretches(id) || id == FlyoutButtons.Cover && bigCover);
            RowPanel.SetInPill(cell, pill is { } p && i >= p.Start && i <= p.End);
            if (id == FlyoutButtons.Cover)
            {
                CoverBox.Width = bigCover ? double.NaN : CoverSize;
                CoverBox.Height = bigCover ? BigCoverHeight : CoverSize;
            }
            if (id == FlyoutButtons.Title)
                TitleBlock.Margin = new Thickness(i > 0 && ids[i - 1] == FlyoutButtons.Cover ? 12 : 0, 0, 6, 0);
            row.Children.Add(cell);
        }
        return row;
    }

    private Dictionary<string, FrameworkElement> PartsById() => new()
    {
        [FlyoutButtons.Cover] = CoverBox,
        [FlyoutButtons.Title] = TitleBlock,
        [FlyoutButtons.Seek] = SeekRow,
        [FlyoutButtons.Chips] = ChipsScroll,
        [FlyoutButtons.Like] = LikeButton,
        [FlyoutButtons.Pin] = PinButton,
        [FlyoutButtons.Dislike] = DislikeButton,
        [FlyoutButtons.Volume] = VolumeButton,
        [FlyoutButtons.Mix] = MixButton,
        [FlyoutButtons.Shuffle] = ShuffleButton,
        [FlyoutButtons.Previous] = PreviousButton,
        [FlyoutButtons.Play] = PlayPauseButton,
        [FlyoutButtons.Next] = NextButton,
        [FlyoutButtons.Repeat] = RepeatButton,
        [FlyoutButtons.Copy] = CopyButton,
        [FlyoutButtons.Clip] = ClipButton,
        [FlyoutButtons.Open] = OpenButton,
    };

    // Ряд, где одни фильтры, без фильтров у песни не занимает места.
    private void ShowChipsRow()
    {
        ChipsScroll.Visibility = _chipCount > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (ChipsScroll.Parent is RowPanel row)
            row.Visibility = row.Children.OfType<UIElement>().Any(c => c.Visibility == Visibility.Visible && c is not Border { Child: null }) ? Visibility.Visible : Visibility.Collapsed;
    }
    private Border NewSeparator()
    {
        var separator = new Border { Width = 1, Height = 14, Margin = new Thickness(2, 0, 2, 0), Opacity = 0.45, VerticalAlignment = VerticalAlignment.Center };
        separator.SetResourceReference(Border.BackgroundProperty, "FgSubtle");
        return separator;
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
        var place = MiniPlacement.Above(widget, workArea, w, h, (int)(GapDip * scale));
        // Туда, куда окно перетащили в прошлый раз, если это место ещё на экране.
        if (_settings.Current is { FlyoutLeft: { } savedLeft, FlyoutTop: { } savedTop })
        {
            var screens = System.Windows.Forms.Screen.AllScreens
                .Select(s => new PixelRect(s.WorkingArea.Left, s.WorkingArea.Top, s.WorkingArea.Width, s.WorkingArea.Height));
            place = MiniPlacement.VisibleOr(place with { Left = savedLeft, Top = savedTop }, place, screens);
            // Место сохранено при другой высоте окна: фильтров микса могло стать больше.
            place = MiniPlacement.InsideArea(place, WorkAreaOf(place));
        }
        Native.SetWindowPos(hwnd, Native.HwndTopmost, place.Left, place.Top, w, h, Native.SwpShowWindow);
        Activate();
        AnimateShow();
    }

    private static PixelRect WorkAreaOf(PixelRect window)
    {
        var area = System.Windows.Forms.Screen.FromRectangle(
            new System.Drawing.Rectangle(window.Left, window.Top, window.Width, window.Height)).WorkingArea;
        return new PixelRect(area.Left, area.Top, area.Width, area.Height);
    }

    // Фильтры микса приходят и уходят при открытом окне. Окно стоит над панелью, поэтому растёт вверх, а не под панель.
    private void KeepBottomOnScreen(double previousHeightDip, double newHeightDip)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (!Native.GetWindowRect(hwnd, out var r))
            return;
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
        // Высоту берём из раскладки: само окно в этот момент ещё старого размера.
        var now = new PixelRect(r.Left, r.Top, r.Right - r.Left, (int)Math.Round(newHeightDip * scale));
        var moved = MiniPlacement.KeepBottom(now, (int)Math.Round(previousHeightDip * scale));
        moved = MiniPlacement.InsideArea(moved, WorkAreaOf(moved));
        Native.SetWindowPos(hwnd, Native.HwndTopmost, moved.Left, moved.Top, moved.Width, moved.Height, Native.SwpShowWindow);
    }

    // Перетаскивание за пустые места карточки; кнопки и ползунки работают как обычно.
    private void OnCardMouseDown(object sender, MouseButtonEventArgs e)
    {
        for (var d = e.OriginalSource as DependencyObject; d is not null && d != Card; d = VisualTreeHelper.GetParent(d))
        {
            if (d is ButtonBase or Slider || d == ChipsScroll)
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
        // Эти кнопки берут цвет при показе состояния, а не из ресурсов: без этого булавка оставалась белой на белом.
        ShowPin();
        Apply(_state);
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
            if (!_seeking && DateTime.UtcNow >= _seekHeldUntil)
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
            var volumeIcon = FindResource(VolumePopupWindow.VolumeIcon(state));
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
            chip.Click += async (_, _) =>
            {
                ScrollChipIntoView(chip);
                await Run(p => p.SelectChipAsync(index));
            };
            Chips.Items.Add(chip);
        }
        _chipCount = chips.Count;
        ShowChipsRow();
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

    // Ползунок тянется с любого места дорожки, а не только за ручку: нажал и повёл (просьба владельца 01.11.2026).
    private void OnSeekMouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        _seeking = true;
        SeekSlider.CaptureMouse();
        SeekSlider.Value = ShowSeekHint(e);
    }

    private void OnSeekMouseMove(object sender, MouseEventArgs e)
    {
        var value = ShowSeekHint(e);
        if (_seeking)
            SeekSlider.Value = value;
    }

    private async void OnSeekMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_seeking)
            return;
        e.Handled = true;
        _seeking = false;
        SeekSlider.ReleaseMouseCapture();
        // Сайт перематывает не сразу: без задержки ручка на миг прыгала назад.
        _seekHeldUntil = DateTime.UtcNow + SeekHold;
        FadeSeekHint(SeekSlider.IsMouseOver ? 1 : 0);
        await Run(p => p.SeekAsync((int)SeekSlider.Value));
    }

    private void OnSeekCaptureLost(object sender, MouseEventArgs e)
    {
        _seeking = false;
        if (!SeekSlider.IsMouseOver)
            FadeSeekHint(0);
    }

    private void OnSeekMouseEnter(object sender, MouseEventArgs e) => FadeSeekHint(1);

    private void OnSeekMouseLeave(object sender, MouseEventArgs e)
    {
        if (!_seeking)
            FadeSeekHint(0);
    }

    private double ShowSeekHint(MouseEventArgs e)
    {
        var x = e.GetPosition(SeekSlider).X;
        var width = SeekSlider.ActualWidth;
        var value = SeekPosition.ValueAt(x, width, SeekThumbDip, SeekSlider.Maximum);
        SeekHoverFill.Width = Math.Clamp(x, 0, width);
        SeekBubbleText.Text = TimeText.Format((int)value);
        SeekBubble.UpdateLayout();
        Canvas.SetLeft(SeekBubble, Math.Clamp(x - SeekBubble.ActualWidth / 2, 0, Math.Max(0, width - SeekBubble.ActualWidth)));
        return value;
    }

    private void FadeSeekHint(double to)
    {
        var fade = new DoubleAnimation(to, TimeSpan.FromMilliseconds(100));
        SeekBubble.BeginAnimation(OpacityProperty, fade);
        SeekHoverFill.BeginAnimation(OpacityProperty, fade);
    }

    // Клик по полоске (без перетаскивания ручки) тоже перематывает.
    private async void OnSeekValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        PositionText.Text = TimeText.Format((int)e.NewValue);
        if (_updating || _seeking)
            return;
        await Run(p => p.SeekAsync((int)e.NewValue));
    }

    // Лента жанров. Плавно: каждый кадр проходит четверть пути до цели.
    private void OnChipsWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        ScrollChipsTo(_chipsTarget - e.Delta * ChipsWheelStep);
    }

    private void ScrollChipIntoView(FrameworkElement chip)
    {
        var left = chip.TransformToAncestor(Chips).Transform(new Point()).X;
        ScrollChipsTo(left - (ChipsScroll.ViewportWidth - chip.ActualWidth) / 2);
    }

    private void ScrollChipsTo(double offset)
    {
        _chipsTarget = Math.Clamp(offset, 0, ChipsScroll.ScrollableWidth);
        if (_chipsStepping)
            return;
        _chipsStepping = true;
        CompositionTarget.Rendering += StepChips;
    }

    // Подписка на каждый кадр снимается всегда: сайт мог прислать список короче, а окно могло закрыться (тогда прокрутка не двигается).
    private void StepChips(object? sender, EventArgs e)
    {
        if (!IsVisible)
        {
            StopChips();
            return;
        }
        var (offset, target, done) = SmoothScroll.Step(ChipsScroll.HorizontalOffset, _chipsTarget, ChipsScroll.ScrollableWidth);
        _chipsTarget = target;
        ChipsScroll.ScrollToHorizontalOffset(offset);
        if (done)
            StopChips();
    }

    private void StopChips()
    {
        _chipsStepping = false;
        CompositionTarget.Rendering -= StepChips;
    }

    private void OnChipsMouseDown(object sender, MouseButtonEventArgs e)
    {
        _chipsPressX = e.GetPosition(ChipsScroll).X;
        _chipsPressOffset = ChipsScroll.HorizontalOffset;
    }

    // Потянули дальше порога: это листание, а не щелчок. Захват отнимает мышь у пилюли, и она не нажмётся.
    private void OnChipsMouseMove(object sender, MouseEventArgs e)
    {
        if (_chipsPressX is not { } pressed || e.LeftButton != MouseButtonState.Pressed)
            return;
        var moved = pressed - e.GetPosition(ChipsScroll).X;
        if (!ChipsScroll.IsMouseCaptured && Math.Abs(moved) < ChipsDragDip)
            return;
        ChipsScroll.CaptureMouse();
        _chipsTarget = Math.Clamp(_chipsPressOffset + moved, 0, ChipsScroll.ScrollableWidth);
        ChipsScroll.ScrollToHorizontalOffset(_chipsTarget);
    }

    private void OnChipsMouseUp(object sender, MouseButtonEventArgs e)
    {
        _chipsPressX = null;
        if (ChipsScroll.IsMouseCaptured)
        {
            ChipsScroll.ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    private void OnChipsScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (!_chipsStepping && !ChipsScroll.IsMouseCaptured)
            _chipsTarget = ChipsScroll.HorizontalOffset;
        var width = ChipsScroll.ActualWidth;
        if (width <= 0)
            return;
        var fade = ChipsFadeDip / width;
        var mask = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        mask.GradientStops.Add(new GradientStop(ChipsScroll.HorizontalOffset > 0.5 ? Colors.Transparent : Colors.Black, 0));
        mask.GradientStops.Add(new GradientStop(Colors.Black, fade));
        mask.GradientStops.Add(new GradientStop(Colors.Black, 1 - fade));
        mask.GradientStops.Add(new GradientStop(ChipsScroll.HorizontalOffset < ChipsScroll.ScrollableWidth - 0.5 ? Colors.Transparent : Colors.Black, 1));
        ChipsScroll.OpacityMask = mask;
    }

    private void OnVolumeButton(object sender, RoutedEventArgs e) => VolumePopup.IsOpen = !VolumePopup.IsOpen;

    // Колесо над кнопкой громкости или над ползунком: по 5 делений.
    private void OnVolumeWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        var volume = Math.Clamp((_pendingVolume ?? _state.Volume) + (e.Delta > 0 ? VolumePopupWindow.WheelStep : -VolumePopupWindow.WheelStep), 0, 100);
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

    private void OnCopyLink(object sender, RoutedEventArgs e) => TrackLink.Copy(CopyButton, _state.VideoId);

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
