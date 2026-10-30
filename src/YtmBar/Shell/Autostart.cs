using Microsoft.Win32;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>Запуск вместе с Windows: запись в HKCU\...\Run, приложение стартует в трей (--tray).</summary>
public static class Autostart
{
    public const string TrayArgument = "--tray";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "YtmBar";

    public static void Apply(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (!enabled)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                return;
            }
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe))
            {
                Log.Warn("Не удалось узнать путь к программе для автозапуска");
                return;
            }
            // Путь переписывается при каждом запуске: если программу перенесли, автозапуск не сломается.
            var command = $"\"{exe}\" {TrayArgument}";
#if DEBUG
            // Отладочная сборка из bin\Debug не перехватывает автозапуск установленной (tools\install.ps1):
            // иначе после разработки Windows запускала бы её, а она ломается при очистке bin.
            if (key.GetValue(ValueName) is string existing && !existing.Equals(command, StringComparison.OrdinalIgnoreCase)
                && System.IO.File.Exists(ExePathOf(existing)))
                return;
#endif
            if (key.GetValue(ValueName) as string != command)
                key.SetValue(ValueName, command);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            Log.Error("Не удалось настроить автозапуск", ex);
        }
    }

    /// <summary>Путь к exe из строки автозапуска: «"C:\...\YtmBar.exe" --tray» → «C:\...\YtmBar.exe».</summary>
    public static string ExePathOf(string command)
    {
        command = command.Trim();
        if (command.StartsWith('"'))
        {
            var end = command.IndexOf('"', 1);
            return end > 0 ? command[1..end] : command.Trim('"');
        }
        var space = command.IndexOf(' ');
        return space > 0 ? command[..space] : command;
    }
}
