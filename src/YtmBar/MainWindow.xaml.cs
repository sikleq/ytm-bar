using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;
using YtmBar.Core;
using YtmBar.Player;
using YtmBar.Shell;

namespace YtmBar;

/// <summary>Главное окно: сайт YouTube Music внутри приложения. Крестик прячет окно в трей.</summary>
public partial class MainWindow : Window
{
    private static readonly IntPtr HwndTopmost = new(-1);
    private const double OffscreenDip = -32000;
    private const double NormalMinWidth = 720;
    private const double NormalMinHeight = 480;

    private bool _exiting;
    private MiniRestore? _mini;

    // Как было до мини-экрана, чтобы вернуть окно на место.
    private sealed record MiniRestore(WindowState State, Rect Bounds, bool WasVisible);

    private const int WmNcLButtonDblClk = 0x00A3;
    private const int WmExitSizeMove = 0x0232;

    public MainWindow()
    {
        InitializeComponent();
        Icon = AppIcon.Image();
        SourceInitialized += (_, _) =>
        {
            WindowChrome.ApplyDark(this);
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WndProc);
        };
    }

    /// <summary>Мини-экран перетащили в новое место (пиксели экрана).</summary>
    public event EventHandler<PixelRect>? MiniMoved;

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_mini is null)
            return IntPtr.Zero;
        // Мини-экран перетаскивается как за заголовок; двойной клик по заголовку развернул бы его на весь экран.
        if (msg == WmNcLButtonDblClk)
            handled = true;
        else if (msg == WmExitSizeMove && Native.GetWindowRect(hwnd, out var r))
            MiniMoved?.Invoke(this, new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top));
        return IntPtr.Zero;
    }

    public event EventHandler<PlayerBridge>? PlayerReady;

    /// <summary>Страница YouTube Music загрузилась (в том числе после перезагрузки).</summary>
    public event EventHandler? PageLoaded;

    /// <summary>Пользователь закрыл мини-экран крестиком окна или Alt+F4.</summary>
    public event EventHandler? MiniCloseRequested;

    public bool IsMini => _mini is not null;

    /// <summary>
    /// Запуск в трей: встроенному браузеру нужно показанное окно, поэтому оно на миг
    /// показывается за пределами экрана и сразу прячется.
    /// </summary>
    public void ShowHiddenForStartup()
    {
        var (left, top) = (Left, Top);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = OffscreenDip;
        Top = OffscreenDip;
        ShowInTaskbar = false;
        ShowActivated = false;
        Show();
        Hide();
        ShowInTaskbar = true;
        ShowActivated = true;
        if (double.IsNaN(left) || double.IsNaN(top))
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Left = (SystemParameters.WorkArea.Width - Width) / 2;
            Top = (SystemParameters.WorkArea.Height - Height) / 2;
        }
        else
        {
            Left = left;
            Top = top;
        }
    }

    public async Task InitializeAsync()
    {
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(null, AppPaths.WebViewData);
            await Web.EnsureCoreWebView2Async(env);
            var core = Web.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            // CSS app-region: drag на мини-экране превращает видео в «заголовок» окна, за который его тянут.
            core.Settings.IsNonClientRegionSupportEnabled = true;
            core.Settings.AreDevToolsEnabled = Debugger.IsAttached;
            core.NewWindowRequested += OnNewWindowRequested;
            core.NavigationStarting += OnNavigationStarting;
            core.NavigationCompleted += (_, e) =>
            {
                Status.Visibility = Visibility.Collapsed;
                if (!e.IsSuccess)
                    Log.Warn($"Страница не загрузилась: {e.WebErrorStatus}");
                else if (YtmUrls.IsFromYtMusic(core.Source))
                    PageLoaded?.Invoke(this, EventArgs.Empty);
            };

            var player = await PlayerBridge.AttachAsync(core);
            PlayerReady?.Invoke(this, player);
            core.Navigate(YtmUrls.Home);
        }
        catch (WebView2RuntimeNotFoundException ex)
        {
            Log.Error("Нет WebView2 Runtime", ex);
            Status.Text = "Не найден компонент Microsoft Edge WebView2. Установите его с сайта Microsoft и перезапустите приложение.";
        }
    }

    /// <summary>Мини-экран клипа: окно без рамки поверх всех окон, в заданном прямоугольнике (пиксели экрана).</summary>
    internal void EnterMini(PixelRect screen)
    {
        _mini ??= new MiniRestore(WindowState, RestoreBounds.IsEmpty ? new Rect(Left, Top, Width, Height) : RestoreBounds, IsVisible);
        // Минимальный размер обычного окна (720×480) иначе растянул бы мини-экран и вытолкнул его за край экрана.
        MinWidth = 0;
        MinHeight = 0;
        WindowState = WindowState.Normal;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        if (!IsVisible)
            Show();
        var hwnd = new WindowInteropHelper(this).Handle;
        WindowChrome.ApplyMiniFrame(this, on: true);
        // Положение в пикселях экрана напрямую, чтобы не пересчитывать масштаб монитора.
        Native.SetWindowPos(hwnd, HwndTopmost, screen.Left, screen.Top, screen.Width, screen.Height, Native.SwpShowWindow);
    }

    public void ExitMini()
    {
        if (_mini is not { } restore)
            return;
        _mini = null;
        WindowChrome.ApplyMiniFrame(this, on: false);
        Topmost = false;
        WindowStyle = WindowStyle.SingleBorderWindow;
        ResizeMode = ResizeMode.CanResize;
        ShowInTaskbar = true;
        MinWidth = NormalMinWidth;
        MinHeight = NormalMinHeight;
        Left = restore.Bounds.Left;
        Top = restore.Bounds.Top;
        Width = restore.Bounds.Width;
        Height = restore.Bounds.Height;
        WindowState = restore.State;
        if (!restore.WasVisible)
            Hide();
    }

    // Ссылки «в новом окне»: вход Google и сам YouTube Music открываем здесь же, чужие сайты в браузере.
    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        switch (LinkPolicy.Classify(e.Uri))
        {
            case LinkTarget.InApp:
                Web.CoreWebView2.Navigate(e.Uri);
                break;
            case LinkTarget.External:
                OpenInBrowser(e.Uri);
                break;
            case LinkTarget.Blocked:
                Log.Warn($"Заблокирована ссылка {e.Uri}");
                break;
        }
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (LinkPolicy.Classify(e.Uri) != LinkTarget.External)
            return;
        e.Cancel = true;
        OpenInBrowser(e.Uri);
    }

    private static void OpenInBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Win32Exception ex)
        {
            Log.Error($"Не удалось открыть {url} в браузере", ex);
        }
    }

    public void ShowFromTray()
    {
        if (IsMini)
            return;
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>Клик по виджету: открыть окно или спрятать, если оно уже на переднем плане.</summary>
    public void Toggle()
    {
        if (IsMini)
            return;
        if (IsVisible && IsActive && WindowState != WindowState.Minimized)
            Hide();
        else
            ShowFromTray();
    }

    public void CloseForExit()
    {
        _exiting = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_exiting)
        {
            e.Cancel = true;
            if (IsMini)
                MiniCloseRequested?.Invoke(this, EventArgs.Empty);
            else
                Hide();
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        Web.Dispose();
        base.OnClosed(e);
    }
}
