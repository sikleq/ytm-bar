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
            if (key.GetValue(ValueName) as string != command)
                key.SetValue(ValueName, command);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            Log.Error("Не удалось настроить автозапуск", ex);
        }
    }
}
