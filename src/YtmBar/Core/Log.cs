using System.IO;

namespace YtmBar.Core;

/// <summary>
/// Простой журнал в папке данных (log.txt). Больше 1 МБ — сдвигается в архив: log.txt → log.1.txt → … → log.4.txt,
/// самый старый стирается. На диске не больше 5 МБ журнала (около двух месяцев при обычном объёме).
/// </summary>
public static class Log
{
    private const long MaxBytes = 1024 * 1024;
    /// <summary>Сколько файлов хранить вместе с текущим.</summary>
    public const int KeptFiles = 5;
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

    /// <summary>log.txt, 2 → log.2.txt.</summary>
    public static string ArchiveFile(string file, int number) =>
        Path.Combine(Path.GetDirectoryName(file)!, $"{Path.GetFileNameWithoutExtension(file)}.{number}{Path.GetExtension(file)}");

    /// <summary>Сдвинуть архив на одно место и начать текущий файл заново; самый старый стирается.</summary>
    public static void Rotate(string file, int keptFiles = KeptFiles)
    {
        File.Delete(ArchiveFile(file, keptFiles - 1));
        for (var n = keptFiles - 2; n >= 1; n--)
        {
            var from = ArchiveFile(file, n);
            if (File.Exists(from))
                File.Move(from, ArchiveFile(file, n + 1));
        }
        File.Move(file, ArchiveFile(file, 1));
    }

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
                var file = new FileInfo(_file);
                if (file.Exists && file.Length > MaxBytes)
                    Rotate(_file);
                File.AppendAllText(_file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} {message}{Environment.NewLine}");
            }
        }
        catch (Exception)
        {
            // Журнал недоступен (диск, нет прав на папку portable-версии): приложение продолжает работать.
        }
    }
}
