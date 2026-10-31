using System.IO;

namespace YtmBar.Core;

/// <summary>
/// Простой журнал в папке данных (log.txt). Больше 1 МБ — переименовывается в log.1.txt (прежний log.1.txt
/// стирается), так что на диске не больше 2 МБ журнала и последние записи перед ротацией не теряются.
/// </summary>
public static class Log
{
    private const long MaxBytes = 1024 * 1024;
    private const string PreviousSuffix = ".1";
    private static readonly object Gate = new();
    private static string _file = AppPaths.LogFile;

    public static void Info(string message) => Write("INFO", message);

    public static void Warn(string message) => Write("WARN", message);

    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex is null ? message : $"{message}: {ex}");

    /// <summary>Для тестов: писать не в журнал приложения пользователя.</summary>
    internal static void RedirectTo(string file)
    {
        lock (Gate)
            _file = file;
    }

    /// <summary>log.txt → log.1.txt.</summary>
    public static string PreviousFile(string file) =>
        Path.Combine(Path.GetDirectoryName(file)!, Path.GetFileNameWithoutExtension(file) + PreviousSuffix + Path.GetExtension(file));

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
                var file = new FileInfo(_file);
                if (file.Exists && file.Length > MaxBytes)
                    file.MoveTo(PreviousFile(_file), overwrite: true);
                File.AppendAllText(_file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} {message}{Environment.NewLine}");
            }
        }
        catch (Exception)
        {
            // Журнал недоступен (диск, нет прав на папку portable-версии): приложение продолжает работать.
        }
    }
}
