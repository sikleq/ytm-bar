using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YtmBar.Core;
using YtmBar.Player;

namespace YtmBar.Shell;

/// <summary>
/// Виджет внутри панели задач (идея FluentFlyout): окно становится дочерним окном Shell_TrayWnd
/// и раз в пару секунд встаёт в свободное место между кнопками панели.
/// </summary>
public partial class TaskbarWidget : Window
{
    private const double PreferredWidthDip = 320;
    private const double MinWidthDip = 210;
    // Уже этого полоски прячутся, чтобы осталось место под название.
    private const double BarsMinWidthDip = 300;
    // Запас под сдвиг значков по центру панели (полкнопки), см. TaskbarLayout.FindSlot.
    private const double IconShiftReserveDip = 24;
    // Окно создаётся за пределами панели, чтобы до первой расстановки не мелькнуть поверх значков.
    private const double OffscreenDip = -32000;
    private const int CoverDecodePixels = 64;
    private static readonly TimeSpan RepositionInterval = TimeSpan.FromSeconds(1);

    private readonly Action _toggleMainWindow;
    private readonly DispatcherTimer _reposition;
    private PlayerBridge? _player;
    private PlayerState _state = PlayerState.Empty;
    private IntPtr _hwnd;
    private IntPtr _parent;
    private bool _probing;
    private bool _placed;
    private bool? _lightTheme;
    private string _coverUrl = "";
    private string _lastProblem = "";

    public TaskbarWidget(Action toggleMainWindow)
    {
        InitializeComponent();
        _toggleMainWindow = toggleMainWindow;
        Left = OffscreenDip;
        Top = OffscreenDip;
        _reposition = new DispatcherTimer { Interval = RepositionInterval };
        _reposition.Tick += async (_, _) => await RepositionSafelyAsync();
    }

    // Таймер срабатывает каждую секунду: любая ошибка пишется в журнал один раз и не показывает окно ошибки.
    private async Task RepositionSafelyAsync()
    {
        try
        {
            await RepositionAsync();
        }
        catch (Exception ex)
        {
            Problem($"Ошибка виджета: {ex}");
        }
    }

    public void Attach(PlayerBridge player)
    {
        _player = player;
        player.StateChanged += (_, state) => Apply(state);
        Apply(player.State);
    }

    public void Start()
    {
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        _reposition.Start();
        _ = RepositionSafelyAsync();
    }

    private void Apply(PlayerState state)
    {
        _state = state;
        TitleText.Text = state.Title;
        ArtistText.Text = state.Artist;
        ShowPlaying(state.Playing);
        SetCover(state.Artwork);
        if (!state.HasTrack)
            HideWidget();
        else if (!_placed)
            _ = RepositionSafelyAsync();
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

    private async Task RepositionAsync()
    {
        if (_probing || _hwnd == IntPtr.Zero)
            return;
        _probing = true;
        try
        {
            ApplyTheme();
            if (!_state.HasTrack)
            {
                HideWidget();
                return;
            }
            var snapshot = await Task.Run(() => TaskbarProbe.Take(Environment.ProcessId));
            if (snapshot is null)
            {
                Problem("Панель задач не найдена");
                HideWidget();
                return;
            }
            if (snapshot.Handle != _parent || !Native.IsWindow(_parent))
                AttachToTaskbar(snapshot.Handle);

            var slot = TaskbarLayout.FindSlot(
                new Span(snapshot.Bounds.Left, snapshot.Bounds.Right), snapshot.Occupied, snapshot.TrayLeft,
                (int)(PreferredWidthDip * snapshot.Scale), (int)(MinWidthDip * snapshot.Scale),
                (int)(IconShiftReserveDip * snapshot.Scale));
            if (slot is not { } s)
            {
                Problem("На панели задач нет свободного места для виджета");
                HideWidget();
                return;
            }
            Place(snapshot, s);
        }
        // UIA бросает ElementNotAvailableException и COMException, когда Проводник перезапускается
        // или панель перестраивается прямо во время обхода.
        catch (Exception ex) when (ex is COMException or InvalidOperationException
                                       or System.Windows.Automation.ElementNotAvailableException)
        {
            Problem($"Ошибка размещения виджета: {ex.Message}");
        }
        finally
        {
            _probing = false;
        }
    }

    private void AttachToTaskbar(IntPtr taskbar)
    {
        var style = (long)Native.GetWindowLongPtr(_hwnd, Native.GwlStyle);
        style = (style & ~Native.WsPopup) | Native.WsChild;
        Native.SetWindowLongPtr(_hwnd, Native.GwlStyle, (IntPtr)style);
        if (Native.SetParent(_hwnd, taskbar) == IntPtr.Zero && Marshal.GetLastPInvokeError() != 0)
        {
            Problem($"SetParent не сработал, код {Marshal.GetLastPInvokeError()}");
            return;
        }
        _parent = taskbar;
        _placed = false;
        Log.Info("Виджет встроен в панель задач");
    }

    private void Place(TaskbarSnapshot snapshot, Span slot)
    {
        var point = new Native.Point { X = slot.Left, Y = snapshot.Bounds.Top };
        Native.ScreenToClient(_parent, ref point);
        Bars.Visibility = slot.Width / snapshot.Scale >= BarsMinWidthDip ? Visibility.Visible : Visibility.Collapsed;
        if (!IsVisible)
        {
            // Сначала ставим окно на место скрытым, потом показываем: иначе WPF покажет его
            // в старой точке, и оно на миг ляжет поверх закреплённых значков.
            Native.SetWindowPos(_hwnd, Native.HwndTop, point.X, point.Y, slot.Width, snapshot.Height,
                Native.SwpNoActivate);
            Show();
        }
        // HWND_TOP: иначе слой XAML самой панели закрывает виджет.
        Native.SetWindowPos(_hwnd, Native.HwndTop, point.X, point.Y, slot.Width, snapshot.Height,
            Native.SwpNoActivate | Native.SwpShowWindow);
        _placed = true;
        _lastProblem = "";
    }

    private void HideWidget()
    {
        if (IsVisible)
            Hide();
        _placed = false;
    }

    private void ApplyTheme()
    {
        var light = SystemTheme.IsTaskbarLight();
        if (_lightTheme == light)
            return;
        _lightTheme = light;
        var ink = light ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White;
        Resources["Fg"] = new SolidColorBrush(ink);
        Resources["FgSubtle"] = new SolidColorBrush(Color.FromArgb(0xB3, ink.R, ink.G, ink.B));
        Resources["Hover"] = new SolidColorBrush(Color.FromArgb(0x1A, ink.R, ink.G, ink.B));
        Resources["Pressed"] = new SolidColorBrush(Color.FromArgb(0x0F, ink.R, ink.G, ink.B));
        Resources["CoverBack"] = new SolidColorBrush(Color.FromArgb(0x33, ink.R, ink.G, ink.B));
    }

    // Одна и та же проблема пишется в журнал один раз, а не каждые 2 секунды.
    private void Problem(string message)
    {
        if (message == _lastProblem)
            return;
        _lastProblem = message;
        Log.Warn(message);
    }

    private void OnInfoClick(object sender, MouseButtonEventArgs e) => _toggleMainWindow();

    private async void OnPrevious(object sender, RoutedEventArgs e) => await Run(p => p.PreviousAsync());

    private async void OnPlayPause(object sender, RoutedEventArgs e)
    {
        // Значок меняется сразу, не дожидаясь ответа страницы; её сообщение потом подтвердит или поправит.
        if (_state.HasTrack)
            ShowPlaying(!_state.Playing);
        await Run(p => p.PlayPauseAsync());
    }

    private void ShowPlaying(bool playing)
    {
        PlayPauseButton.Content = FindResource(playing ? "Icon.Pause" : "Icon.PlayArrow");
        PlayPauseButton.ToolTip = playing ? "Пауза" : "Играть";
        Bars.Playing = playing;
    }

    private async void OnNext(object sender, RoutedEventArgs e) => await Run(p => p.NextAsync());

    private async Task Run(Func<PlayerBridge, Task<bool>> command)
    {
        if (_player is not null)
            await command(_player);
    }
}
