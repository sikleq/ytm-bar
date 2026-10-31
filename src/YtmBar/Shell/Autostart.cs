using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Запуск вместе с Windows: ярлык «YTM Bar.lnk» в папке «Автозагрузка», приложение стартует в трей (--tray).
/// Не запись в HKCU\...\Run: 31.10.2026 Windows 11 (сборка 26300) при двух входах подряд пропустила её
/// (журнал Shell-Core: OneDrive, Steam, Discord, Edge запущены, YtmBar и Claude — нет, хотя отметка «включено»
/// стояла), а ярлык Telegram из «Автозагрузки» запустился.
/// </summary>
public static class Autostart
{
    public const string TrayArgument = "--tray";
    public const string ShortcutName = "YTM Bar.lnk";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "YtmBar";
    private const string ApprovedRunKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ApprovedFolderKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";
    private static readonly byte[] ApprovedValue = [2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    private static string ShortcutPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), ShortcutName);

    /// <summary>Ярлык автозапуска уже есть (например, его поставил установщик).</summary>
    public static bool IsEnabled() => File.Exists(ShortcutPath);

    public static void Apply(bool enabled)
    {
        try
        {
            var exe = Environment.ProcessPath;
            RemoveOldRunEntry(exe);
            var current = ReadShortcutTarget(ShortcutPath);
            if (!enabled)
            {
                // Убираем только свой ярлык: portable-версия с выключенным автозапуском не должна стирать
                // автозапуск установленной (запись 30.10.2026 — стёрла).
                if (current is not null && ShouldRemove(current, exe))
                {
                    File.Delete(ShortcutPath);
                    // Вместе с отметкой: иначе выключение из диспетчера задач (03) не дало бы включить снова из меню.
                    DeleteValue(ApprovedFolderKey, ShortcutName);
                }
                return;
            }
            if (string.IsNullOrEmpty(exe))
            {
                Log.Warn("Не удалось узнать путь к программе для автозапуска");
                return;
            }
            // Сборка разработчика (bin\Debug, bin\Release, dist\app) не перехватывает рабочий автозапуск установленной
            // или portable-версии: эти папки пересобираются и стираются, и Windows запускала бы пустое место.
            if (current is not null && !current.Equals(exe, StringComparison.OrdinalIgnoreCase) && File.Exists(current)
                && IsBuildFolder(exe))
                return;
            // Путь переписывается при каждом запуске: если программу перенесли, автозапуск не сломается.
            if (!exe.Equals(current, StringComparison.OrdinalIgnoreCase))
                WriteShortcut(ShortcutPath, exe);
            Approve();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException
            or COMException)
        {
            Log.Error("Не удалось настроить автозапуск", ex);
        }
    }

    // Запись Run от версий до 31.10.2026: своя или на удалённый exe убирается вместе с её отметкой,
    // иначе при удалении ярлыка в «Автозагрузке» программа всё равно числилась бы в автозапуске.
    private static void RemoveOldRunEntry(string? exe)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (key?.GetValue(RunValue) is not string command || !ShouldRemove(ExePathOf(command), exe))
            return;
        key.DeleteValue(RunValue, throwOnMissingValue: false);
        DeleteValue(ApprovedRunKey, RunValue);
    }

    /// <summary>
    /// Отметка «включено» в StartupApproved, как её ставит диспетчер задач. Выключение в диспетчере задач (03 …)
    /// не трогаем.
    /// </summary>
    private static void Approve()
    {
        using var key = Registry.CurrentUser.CreateSubKey(ApprovedFolderKey);
        if (NeedsApproval(key.GetValue(ShortcutName) as byte[]))
            key.SetValue(ShortcutName, ApprovedValue, RegistryValueKind.Binary);
    }

    private static void DeleteValue(string keyPath, string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
    }

    /// <summary>Куда ведёт ярлык; null — ярлыка нет.</summary>
    private static string? ReadShortcutTarget(string path) =>
        File.Exists(path) ? WithShortcut(path, link => (string)link.TargetPath) : null;

    private static void WriteShortcut(string path, string exe) => WithShortcut(path, link =>
    {
        link.TargetPath = exe;
        link.Arguments = TrayArgument;
        link.WorkingDirectory = Path.GetDirectoryName(exe);
        link.IconLocation = $"{exe},0";
        link.Description = "YTM Bar в трее при входе в Windows";
        link.Save();
        return 0;
    });

    private static T WithShortcut<T>(string path, Func<dynamic, T> use)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new COMException("Нет WScript.Shell");
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic link = shell.CreateShortcut(path);
        try
        {
            return use(link);
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
            Marshal.FinalReleaseComObject(shell);
        }
    }

    /// <summary>Ставить отметку, только если её нет: чётный первый байт — включено, нечётный — выключил пользователь.</summary>
    public static bool NeedsApproval(byte[]? current) => current is not { Length: > 0 };

    /// <summary>Отметка Windows «выключено» (нечётный первый байт: 03 из диспетчера задач или «Параметров»).</summary>
    public static bool IsDisabledMark(byte[]? mark) => mark is { Length: > 0 } && (mark[0] & 1) == 1;

    /// <summary>Автозапуск выключен в диспетчере задач или в «Параметрах → Приложения → Автозагрузка».</summary>
    public static bool IsBlockedByWindows()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(ApprovedFolderKey);
            return IsDisabledMark(key?.GetValue(ShortcutName) as byte[]);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return false;
        }
    }

    /// <summary>Снять запрет Windows: человек сам включил автозапуск в меню программы.</summary>
    public static void Unblock()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(ApprovedFolderKey);
            key.SetValue(ShortcutName, ApprovedValue, RegistryValueKind.Binary);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Log.Error("Не удалось включить автозапуск", ex);
        }
    }

    /// <summary>exe лежит в папке сборки (bin или dist), а не там, куда программу поставили.</summary>
    public static bool IsBuildFolder(string exe)
    {
        var parts = exe.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return parts.Any(p => p.Equals("bin", StringComparison.OrdinalIgnoreCase) || p.Equals("dist", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Выключая автозапуск, убрать его: он наш или указывает на exe, которого уже нет.</summary>
    public static bool ShouldRemove(string target, string? ownExe, Func<string, bool>? exists = null) =>
        string.Equals(target, ownExe, StringComparison.OrdinalIgnoreCase) || !(exists ?? File.Exists)(target);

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
