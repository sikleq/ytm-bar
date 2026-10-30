using System.IO;

namespace YtmBar.Core;

public static class AppPaths
{
    public static string DataRoot { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YtmBar");

    /// <summary>Профиль встроенного браузера: здесь живёт вход в аккаунт Google.</summary>
    public static string WebViewData { get; } = Path.Combine(DataRoot, "WebView2");

    public static string LogFile { get; } = Path.Combine(DataRoot, "log.txt");

    public static string SettingsFile { get; } = Path.Combine(DataRoot, "settings.json");
}
