using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using YtmBar.Core;
using YtmBar.Player;
using YtmBar.Shell;

namespace YtmBar;

/// <summary>Главное окно: сайт YouTube Music внутри приложения. Крестик прячет окно в трей.</summary>
public partial class MainWindow : Window
{
    private bool _exiting;

    public MainWindow()
    {
        InitializeComponent();
        Icon = AppIcon.Image();
        SourceInitialized += (_, _) => WindowChrome.ApplyDark(this);
    }

    public event EventHandler<PlayerBridge>? PlayerReady;

    public async Task InitializeAsync()
    {
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(null, AppPaths.WebViewData);
            await Web.EnsureCoreWebView2Async(env);
            var core = Web.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDevToolsEnabled = Debugger.IsAttached;
            core.NewWindowRequested += OnNewWindowRequested;
            core.NavigationStarting += OnNavigationStarting;
            core.NavigationCompleted += (_, e) =>
            {
                Status.Visibility = Visibility.Collapsed;
                if (!e.IsSuccess)
                    Log.Warn($"Страница не загрузилась: {e.WebErrorStatus}");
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
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>Клик по виджету: открыть окно или спрятать, если оно уже на переднем плане.</summary>
    public void Toggle()
    {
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
