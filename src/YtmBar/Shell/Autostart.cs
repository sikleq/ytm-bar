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
            var exe = Environment.ProcessPath;
            if (!enabled)
            {
                // Убираем только свою запись: portable-версия с выключенным автозапуском не должна стирать
                // автозапуск установленной (запись 30.10.2026 — стёрла).
                if (key.GetValue(ValueName) is string current && ShouldRemove(current, exe))
                {
                    key.DeleteValue(ValueName, throwOnMissingValue: false);
                    // Вместе с отметкой: иначе выключение из диспетчера задач (03) не дало бы включить снова из меню.
                    using var approved = Registry.CurrentUser.CreateSubKey(ApprovedKey);
                    approved.DeleteValue(ValueName, throwOnMissingValue: false);
                }
                return;
            }
            if (string.IsNullOrEmpty(exe))
            {
                Log.Warn("Не удалось узнать путь к программе для автозапуска");
                return;
            }
            // Путь переписывается при каждом запуске: если программу перенесли, автозапуск не сломается.
            var command = $"\"{exe}\" {TrayArgument}";
            // Сборка разработчика (bin\Debug, bin\Release, dist\app) не перехватывает рабочий автозапуск установленной
            // или portable-версии: эти папки пересобираются и стираются, и Windows запускала бы пустое место
            // (аудит 31.10.2026: раньше защита была только в отладочной сборке).
            if (key.GetValue(ValueName) is string existing && !existing.Equals(command, StringComparison.OrdinalIgnoreCase)
                && System.IO.File.Exists(ExePathOf(existing)) && IsBuildFolder(exe))
                return;
            if (key.GetValue(ValueName) as string != command)
                key.SetValue(ValueName, command);
            Approve();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            Log.Error("Не удалось настроить автозапуск", ex);
        }
    }

    /// <summary>
    /// Отметка «включено» в StartupApproved\Run, как её ставит диспетчер задач. Без неё Windows 11 (сборка 26300)
    /// при входе пропускает запись Run: 31.10.2026 журнал Shell-Core запустил только записи с отметкой.
    /// Выключение в диспетчере задач (03 …) не трогаем.
    /// </summary>
    private static void Approve()
    {
        using var key = Registry.CurrentUser.CreateSubKey(ApprovedKey);
        if (NeedsApproval(key.GetValue(ValueName) as byte[]))
            key.SetValue(ValueName, ApprovedValue, RegistryValueKind.Binary);
    }

    /// <summary>Ставить отметку, только если её нет: чётный первый байт — включено, нечётный — выключил пользователь.</summary>
    public static bool NeedsApproval(byte[]? current) => current is not { Length: > 0 };

    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private static readonly byte[] ApprovedValue = [2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    /// <summary>exe лежит в папке сборки (bin или dist), а не там, куда программу поставили.</summary>
    public static bool IsBuildFolder(string exe)
    {
        var parts = exe.Split(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
        return parts.Any(p => p.Equals("bin", StringComparison.OrdinalIgnoreCase) || p.Equals("dist", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Выключая автозапуск, удалить запись: она наша или указывает на exe, которого уже нет.</summary>
    public static bool ShouldRemove(string command, string? ownExe, Func<string, bool>? exists = null)
    {
        var target = ExePathOf(command);
        return string.Equals(target, ownExe, StringComparison.OrdinalIgnoreCase)
            || !(exists ?? System.IO.File.Exists)(target);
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
