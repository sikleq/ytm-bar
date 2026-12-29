using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using YtmBar.Core;
using YtmBar.Player;

namespace YtmBar.Shell;

/// <summary>
/// Вертикальный ползунок громкости над блоком громкости на панели задач.
/// Наведение на блок показывает его без перехвата фокуса (видно, как меняется громкость от колеса) и прячет,
/// когда мышь ушла; клик по блоку закрепляет окно — тогда оно закрывается кликом мимо и Esc.
/// </summary>
public partial class VolumePopupWindow : Window
{
    // События «мышь ушла» от окна внутри панели задач приходят с задержкой до ~2 с, поэтому положение курсора
    // проверяется само: каждые 30 мс, и окно прячется, если курсор 60 мс вне блока и вне окна
    // (окно нижним краем-тенью заходит на блок, так что путь мыши от блока к ползунку не выходит наружу).
    private static readonly TimeSpan HoverPoll = TimeSpan.FromMilliseconds(30);
    private static readonly TimeSpan HoverHideAfter = TimeSpan.FromMilliseconds(60);
    private readonly DispatcherTimer _hoverHide;
    private bool _clickOpened;
    private PixelRect _anchor;
    private DateTime? _outsideSince;

    /// <summary>Шаг громкости колесом мыши и сочетанием клавиш: из настроек (App обновляет при их изменении).</summary>
    public static int WheelStep { get; set; } = HotkeyMap.VolumeStep;
    private const double GapDip = 4;
    private static readonly TimeSpan Throttle = TimeSpan.FromMilliseconds(60);
    // Клик по блоку сразу после закрытия кликом мимо не должен открыть окно снова.
    private static readonly TimeSpan ReopenGuard = TimeSpan.FromMilliseconds(300);

    private readonly DispatcherTimer _timer;
    private PlayerBridge? _player;
    private PlayerState _state = PlayerState.Empty;
    private int? _pending;
    private bool _updating;
    private DateTime _hiddenAt = DateTime.MinValue;

    public VolumePopupWindow()
    {
        InitializeComponent();
        QuickTips.Attach(this);
        _timer = new DispatcherTimer { Interval = Throttle };
        _timer.Tick += async (_, _) => await FlushAsync();
        _hoverHide = new DispatcherTimer { Interval = HoverPoll };
        _hoverHide.Tick += (_, _) => CheckHover();
        Deactivated += (_, _) =>
        {
            if (_clickOpened)
                HidePopup();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                HidePopup();
        };
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            Native.MakeToolWindow(hwnd);
            WindowChrome.DisableTransitions(hwnd);
        };
    }

    public void Attach(PlayerBridge player)
    {
        _player = player;
        player.StateChanged += (_, s) => Apply(s);
        Apply(player.State);
    }

    /// <summary>Мышь над блоком: показать, не забирая фокус, и следить за курсором.</summary>
    internal void ShowForHover(PixelRect anchor, PixelRect workArea)
    {
        _anchor = anchor;
        _outsideSince = null;
        if (!IsVisible)
            Place(anchor, workArea, activate: false);
        if (!_clickOpened)
            _hoverHide.Start();
    }

    /// <summary>Мышь ушла с блока: дальше решает проверка курсора (окно могло быть под ним).</summary>
    internal void HoverLeft() => CheckHover();

    private void CheckHover()
    {
        if (_clickOpened || !IsVisible)
        {
            _hoverHide.Stop();
            return;
        }
        if (!Native.GetCursorPos(out var cursor))
            return;
        var inside = Contains(_anchor, cursor)
            || Native.GetWindowRect(new WindowInteropHelper(this).Handle, out var r)
               && cursor.X >= r.Left && cursor.X < r.Right && cursor.Y >= r.Top && cursor.Y < r.Bottom;
        if (inside)
        {
            _outsideSince = null;
            return;
        }
        _outsideSince ??= DateTime.UtcNow;
        if (DateTime.UtcNow - _outsideSince >= HoverHideAfter)
            HidePopup();
    }

    private static bool Contains(PixelRect rect, Native.Point p) =>
        p.X >= rect.Left && p.X < rect.Right && p.Y >= rect.Top && p.Y < rect.Bottom;

    /// <summary>Клик по блоку: закрепить открытым (закроется кликом мимо) или закрыть закреплённое.</summary>
    internal void Toggle(PixelRect anchor, PixelRect workArea)
    {
        if (IsVisible && _clickOpened)
        {
            HidePopup();
            return;
        }
        if (!IsVisible && DateTime.UtcNow - _hiddenAt < ReopenGuard)
            return;
        _hoverHide.Stop();
        _anchor = anchor;
        if (!IsVisible)
            Place(anchor, workArea, activate: true);
        _clickOpened = true;
        Activate();
    }

    private void Place(PixelRect anchor, PixelRect workArea, bool activate)
    {
        PopupInk.Fill(Resources, SystemTheme.IsTaskbarLight());
        ShowActivated = activate;
        Show();
        UpdateLayout();
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var w = (int)(ActualWidth * scale);
        var h = (int)(ActualHeight * scale);
        var left = Math.Clamp((anchor.Left + anchor.Right) / 2 - w / 2, workArea.Left, workArea.Right - w);
        var top = anchor.Top - h - (int)(GapDip * scale) + (int)(10 * scale); // +10: тень окна заходит на панель
        var flags = Native.SwpShowWindow | (activate ? 0 : Native.SwpNoActivate);
        Native.SetWindowPos(new WindowInteropHelper(this).Handle, Native.HwndTopmost, left, top, w, h, flags);
    }

    private void HidePopup()
    {
        _hoverHide.Stop();
        if (!IsVisible)
            return;
        _clickOpened = false;
        _hiddenAt = DateTime.UtcNow;
        Hide();
    }

    private void Apply(PlayerState state)
    {
        _state = state;
        _updating = true;
        if (_pending is null && !Slider.IsMouseCaptureWithin)
            Slider.Value = state.Muted ? 0 : state.Volume;
        _updating = false;
        ValueText.Text = state.Muted ? "выкл" : $"{state.Volume}%";
        MuteButton.Content = FindResource(VolumeIcon(state));
        MuteButton.ToolTip = state.Muted ? "Включить звук" : "Выключить звук";
    }

    public static string VolumeIcon(PlayerState s) =>
        s.Muted || s.Volume == 0 ? "Icon.VolumeOff" : s.Volume < 50 ? "Icon.VolumeDown" : "Icon.VolumeUp";

    private void OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating)
            return;
        Queue((int)Math.Round(e.NewValue));
    }

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        var volume = Math.Clamp((_pending ?? _state.Volume) + (e.Delta > 0 ? WheelStep : -WheelStep), 0, 100);
        _updating = true;
        Slider.Value = volume;
        _updating = false;
        Queue(volume);
    }

    private void Queue(int volume)
    {
        _pending = volume;
        ValueText.Text = $"{volume}%";
        if (!_timer.IsEnabled)
            _timer.Start();
    }

    private async Task FlushAsync()
    {
        _timer.Stop();
        if (_pending is not { } volume || _player is null)
            return;
        _pending = null;
        await _player.SetVolumeAsync(volume);
    }

    private async void OnMute(object sender, RoutedEventArgs e)
    {
        if (_player is not null)
            await _player.ToggleMuteAsync();
    }
}
