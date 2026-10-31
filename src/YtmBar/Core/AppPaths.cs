using System.IO;

namespace YtmBar.Core;

/// <summary>
/// Где лежат данные приложения: вход Google (профиль браузера), настройки, журнал. Обычная установка — в
/// %LOCALAPPDATA%\YtmBar. Portable-версия (рядом с exe лежит portable.txt) — в папке Data рядом с exe, чтобы всё
/// переносилось вместе с папкой программы и ничего не оставалось на компьютере.
/// </summary>
public static class AppPaths
{
    public const string PortableMarker = "portable.txt";
    public const string PortableDataFolder = "Data";

    // Папка самого exe: релиз собран в один файл, и папка сборки может отличаться от той, где лежит exe.
    private static readonly string ExeDir =
        Path.GetDirectoryName(Environment.ProcessPath) is { Length: > 0 } dir ? dir : AppContext.BaseDirectory;

    public static string DataRoot { get; } = ChooseDataRoot(ExeDir,
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), File.Exists);

    public static bool IsPortable { get; } = File.Exists(Path.Combine(ExeDir, PortableMarker));

    /// <summary>Профиль встроенного браузера: здесь живёт вход в аккаунт Google.</summary>
    public static string WebViewData { get; } = Path.Combine(DataRoot, "WebView2");

    public static string LogFile { get; } = Path.Combine(DataRoot, "log.txt");

    public static string SettingsFile { get; } = Path.Combine(DataRoot, "settings.json");

    public static string ChooseDataRoot(string exeDir, string localAppData, Func<string, bool> fileExists) =>
        fileExists(Path.Combine(exeDir, PortableMarker))
            ? Path.Combine(exeDir, PortableDataFolder)
            : Path.Combine(localAppData, "YtmBar");
}
