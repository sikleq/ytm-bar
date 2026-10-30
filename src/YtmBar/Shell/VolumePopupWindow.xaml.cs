using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using YtmBar.Core;
using YtmBar.Player;

namespace YtmBar.Shell;

/// <summary>Вертикальный ползунок громкости над блоком громкости на панели задач. Закрывается кликом мимо и Esc.</summary>
public partial class VolumePopupWindow : Window
{
    public const int WheelStep = 5;
    private const double GapDip = 4;
    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x00000080;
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
        _timer = new DispatcherTimer { Interval = Throttle };
        _timer.Tick += async (_, _) => await FlushAsync();
        Deactivated += (_, _) => HidePopup();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                HidePopup();
        };
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            Native.SetWindowLongPtr(hwnd, GwlExStyle, (IntPtr)((long)Native.GetWindowLongPtr(hwnd, GwlExStyle) | WsExToolWindow));
        };
    }

    public void Attach(PlayerBridge player)
    {
        _player = player;
        player.StateChanged += (_, s) => Apply(s);
        Apply(player.State);
    }

    /// <summary>Открыть над блоком (пиксели экрана) или закрыть, если уже открыто.</summary>
    internal void Toggle(PixelRect anchor, PixelRect workArea)
    {
        if (IsVisible)
        {
            HidePopup();
            return;
        }
        if (DateTime.UtcNow - _hiddenAt < ReopenGuard)
            return;
        Show();
        UpdateLayout();
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var w = (int)(ActualWidth * scale);
        var h = (int)(ActualHeight * scale);
        var left = Math.Clamp((anchor.Left + anchor.Right) / 2 - w / 2, workArea.Left, workArea.Right - w);
        var top = anchor.Top - h - (int)(GapDip * scale) + (int)(10 * scale); // +10: тень окна заходит на панель
        Native.SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), left, top, w, h, Native.SwpShowWindow);
        Activate();
    }

    private void HidePopup()
    {
        if (!IsVisible)
            return;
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
