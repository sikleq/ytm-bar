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
        SizeChanged += (_, _) => FitBrowserToMini();
        SourceInitialized += (_, _) =>
        {
            WindowChrome.ApplyDark(this);
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(MiniWndProc);
        };
    }

    public event EventHandler<PlayerBridge>? PlayerReady;

    /// <summary>Страница YouTube Music загрузилась (в том числе после перезагрузки).</summary>
    public event EventHandler? PageLoaded;

    /// <summary>Процесс встроенного браузера упал. Что с этим делать — <see cref="BrowserRecovery"/>.</summary>
    public event EventHandler<CoreWebView2ProcessFailedKind>? BrowserFailed;

    // Где было окно до ухода в трей. null: окно открыто или мини-экран.
    private (double Left, double Top, WindowState State)? _parkedFrom;

    /// <summary>Окно в трее: стоит за краем экрана.</summary>
    public bool IsParked => _parkedFrom is not null;

    /// <summary>
    /// Запуск в трей. Окно сразу уходит за край экрана, см. <see cref="Park"/>.
    /// </summary>
    public void ShowHiddenForStartup()
    {
        Park();
        PageLoaded += OnStartupPageLoaded;
    }

    private void OnStartupPageLoaded(object? sender, EventArgs e)
    {
        PageLoaded -= OnStartupPageLoaded;
        if (_parkedFrom is not null)
            Log.Info("Страница открыта, окно в трее");
    }

    /// <summary>
    /// «В трее» окно не прячется, а стоит показанным за краем экрана (без значка на панели и в Alt+Tab).
    /// В спрятанном окне запуск браузера может висеть бесконечно (WebView2Feedback #911, #1888; при входе в Windows
    /// 31.10.2026 окно было чёрным), а работающая страница не рисует кадры и отвечает медленно: «следующий трек» при
    /// спрятанном окне 1–6 с, за краем экрана 0,5–1,2 с, при открытом 0,3 с (замер 01.11.2026).
    /// </summary>
    private void Park()
    {
        if (_parkedFrom is not null)
            return;
        var state = WindowState;
        // Развёрнутое окно за край не переставить; его размер и место вернутся вместе с состоянием.
        // Окно уже спрятано (OnClosing): «развёрнуто» снимается с самого окна, иначе Windows вернёт его на экран.
        if (state == WindowState.Maximized)
            WindowParking.DropMaximized(this, OffscreenDip);
        WindowState = WindowState.Normal;
        _parkedFrom = (Left, Top, state);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = OffscreenDip;
        Top = OffscreenDip;
        ShowInTaskbar = false;
        ShowActivated = false;
        SetToolWindow(new WindowInteropHelper(this).EnsureHandle(), on: true);
        Show();
        ApplyMemoryLevel();
    }

    // В трее страницу никто не видит: браузер отдаёт часть оперативной памяти на диск, скрипты и звук работают.
    // Замер 02.11.2026: на паузе занято меньше на 80–190 МБ, запуск и переключение песен не медленнее.
    private void ApplyMemoryLevel()
    {
        if (Web.CoreWebView2 is { } core)
            core.MemoryUsageTargetLevel = IsParked ? CoreWebView2MemoryUsageTargetLevel.Low : CoreWebView2MemoryUsageTargetLevel.Normal;
    }

    // Вернуть окну обычный вид: значок на панели, Alt+Tab, своё место на экране.
    private void Unpark()
    {
        if (TakeParkedPlace() is not { } from)
            return;
        SetToolWindow(new WindowInteropHelper(this).Handle, on: false);
        ShowInTaskbar = true;
        ShowActivated = true;
        Left = from.Left;
        Top = from.Top;
        WindowState = from.State;
    }

    // Запомненное место; у окна, которое ещё ни разу не открывали, его нет: тогда по центру.
    private (double Left, double Top, WindowState State)? TakeParkedPlace()
    {
        if (_parkedFrom is not { } from)
            return null;
        _parkedFrom = null;
        ApplyMemoryLevel();
        return double.IsNaN(from.Left) || double.IsNaN(from.Top)
            ? (SystemParameters.WorkArea.Left + Math.Max(0, (SystemParameters.WorkArea.Width - Width) / 2),
                SystemParameters.WorkArea.Top + Math.Max(0, (SystemParameters.WorkArea.Height - Height) / 2), from.State)
            : from;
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
        ApplyMemoryLevel();
        core.Settings.IsStatusBarEnabled = false;
        // CSS app-region: drag на мини-экране превращает видео в «заголовок» окна, за который его тянут.
        core.Settings.IsNonClientRegionSupportEnabled = true;
        core.Settings.AreDevToolsEnabled = Debugger.IsAttached;
        core.NewWindowRequested += OnNewWindowRequested;
        core.NavigationStarting += OnNavigationStarting;
        core.ProcessFailed += (_, e) =>
        {
            if (_exiting)
                return;
            Log.Warn($"Процесс браузера упал: {e.ProcessFailedKind}, причина {e.Reason}, код {e.ExitCode}");
            BrowserFailed?.Invoke(this, e.ProcessFailedKind);
        };
        core.NavigationCompleted += (_, e) =>
        {
            Status.Visibility = Visibility.Collapsed;
            if (!e.IsSuccess)
                RetryWhenOnline(core, e.WebErrorStatus);
            else
            {
                _loadFailures = 0;
                if (YtmUrls.IsFromYtMusic(core.Source))
                    PageLoaded?.Invoke(this, EventArgs.Empty);
            }
        };

        var player = await PlayerBridge.AttachAsync(core);
        Log.Info("Браузер: скрипт страницы подключён");
        PlayerReady?.Invoke(this, player);
        core.Navigate(YtmUrls.Home);
    }

    private int _loadFailures;

    /// <summary>
    /// Сразу после входа в Windows сети бывает ещё нет: страница не загрузилась — пробуем снова через 5, 10, 20…
    /// (не реже раза в минуту), пока не откроется. Отмена перехода (пользователь ушёл со страницы) — не ошибка сети.
    /// </summary>
    private async void RetryWhenOnline(CoreWebView2 core, CoreWebView2WebErrorStatus status)
    {
        if (!PageRetry.ShouldRetry(status))
        {
            Log.Warn($"Страница не загрузилась: {status}");
            return;
        }
        var delay = PageRetry.Delay(_loadFailures++);
        if (_loadFailures == 1)
            Log.Warn($"Страница не загрузилась ({status}), повторяю, пока не появится сеть");
        await Task.Delay(delay);
        if (_exiting)
            return;
        try
        {
            core.Navigate(YtmUrls.Home);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or ObjectDisposedException)
        {
            Log.Warn($"Повтор загрузки страницы не удался: {ex.Message}");
        }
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
                Log.Warn($"Заблокирована ссылка {LinkPolicy.ForLog(e.Uri)}");
                break;
        }
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        var target = LinkPolicy.Classify(e.Uri);
        if (target == LinkTarget.InApp || e.Uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase))
            return;
        e.Cancel = true;
        // Файл, перетащенный в окно, или чужая схема: не открываем нигде.
        if (target == LinkTarget.External)
            OpenInBrowser(e.Uri);
        else
            Log.Warn($"Заблокирован переход {LinkPolicy.ForLog(e.Uri)}");
    }

    private static void OpenInBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Win32Exception ex)
        {
            // Без текста ошибки: Windows вставляет в него весь адрес.
            Log.Error($"Не удалось открыть {LinkPolicy.ForLog(url)} в браузере (код {ex.NativeErrorCode})");
        }
    }

    /// <summary>Пользователь закрыл обычное окно: программа осталась в трее.</summary>
    public event EventHandler? ClosedToTray;

    public void AttachSettings(SettingsMenu menu, SettingsService settings)
    {
        SettingsPage.Attach(menu, settings);
        SettingsPage.CloseRequested += (_, _) => CloseSettings();
    }

    /// <summary>
    /// Вкладка настроек. Браузер — отдельное окно Windows и рисуется поверх любых элементов WPF, поэтому на время вкладки он
    /// скрыт; музыка при этом продолжает играть.
    /// </summary>
    public void OpenSettings()
    {
        Web.Visibility = Visibility.Hidden;
        SettingsPage.Visibility = Visibility.Visible;
        SettingsPage.Refresh();
        SettingsPage.Focus();
    }

    private void CloseSettings()
    {
        SettingsPage.Visibility = Visibility.Collapsed;
        Web.Visibility = Visibility.Visible;
    }

    public void ShowFromTray()
    {
        if (IsMini)
            return;
        // Открыли из трея, пока страница ещё грузится: окно выезжает на своё место.
        Unpark();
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
            {
                CloseSettings();
                // Сначала спрятать: так фокус уходит к другому окну, и окно не остаётся активным за краем экрана.
                Hide();
                Park();
                ClosedToTray?.Invoke(this, EventArgs.Empty);
            }
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        Web.Dispose();
        base.OnClosed(e);
    }
}
