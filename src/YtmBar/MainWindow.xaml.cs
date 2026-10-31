using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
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
    private const double OffscreenDip = -32000;

    private bool _exiting;

    public MainWindow()
    {
        InitializeComponent();
        Icon = AppIcon.Image();
        SourceInitialized += (_, _) =>
        {
            WindowChrome.ApplyDark(this);
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(MiniWndProc);
        };
    }

    public event EventHandler<PlayerBridge>? PlayerReady;

    /// <summary>Страница YouTube Music загрузилась (в том числе после перезагрузки).</summary>
    public event EventHandler? PageLoaded;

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

    private const int BrowserStartAttempts = 3;
    private static readonly TimeSpan BrowserRetryDelay = TimeSpan.FromSeconds(3);

    public async Task InitializeAsync()
    {
        // Браузер может не запуститься с первого раза: после аварийного закрытия папку профиля ещё держат
        // старые процессы msedgewebview2 (аудит 31.10.2026). Тогда пробуем ещё раз через 3 с.
        for (var attempt = 1; attempt <= BrowserStartAttempts; attempt++)
        {
            try
            {
                await StartBrowserAsync();
                return;
            }
            catch (WebView2RuntimeNotFoundException ex)
            {
                Log.Error("Нет WebView2 Runtime", ex);
                Status.Text = "Не найден компонент Microsoft Edge WebView2. Установите его с сайта Microsoft и перезапустите приложение.";
                return;
            }
            catch (Exception ex) when (Web.CoreWebView2 is null
                && ex is COMException or InvalidOperationException or UnauthorizedAccessException or IOException)
            {
                Log.Error($"Встроенный браузер не запустился (попытка {attempt})", ex);
                if (attempt == BrowserStartAttempts)
                {
                    Status.Text = "Не удалось запустить встроенный браузер. Закройте YTM Bar в трее и запустите снова.";
                    return;
                }
                Status.Text = "Встроенный браузер не запустился, пробую ещё раз…";
                await Task.Delay(BrowserRetryDelay);
            }
        }
    }

    private async Task StartBrowserAsync()
    {
        // Шаги пишутся в журнал: при входе в Windows 31.10.2026 браузер запустился, но страница так и не открылась,
        // и по журналу было не понять, на каком шаге он встал.
        Log.Info("Браузер: запуск");
        var env = await CoreWebView2Environment.CreateAsync(null, AppPaths.WebViewData);
        Log.Info($"Браузер: окружение готово (WebView2 {env.BrowserVersionString})");
        await Web.EnsureCoreWebView2Async(env);
        Log.Info("Браузер: окно браузера готово");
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
        Log.Info("Браузер: скрипт страницы подключён");
        PlayerReady?.Invoke(this, player);
        core.Navigate(YtmUrls.Home);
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
