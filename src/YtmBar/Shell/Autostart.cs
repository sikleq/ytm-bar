using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Запуск вместе с Windows в трей (--tray): задание Планировщика «YTM Bar» при входе пользователя.
/// Не ярлык в «Автозагрузке»: её Проводник выполняет последней, после очереди записей Run, ожидая до 30 с на каждую
/// (замер 01.11.2026: старт через 188 с после входа, сам запуск занимает 3 с). Ярлык остаётся запасным вариантом, если
/// задание создать нельзя (например, запрет администратора), и входом для установщика: он ставит ярлык, а программа при
/// первом запуске заменяет его заданием.
/// Запись в HKCU\...\Run, сделанная из оболочки приложения Claude (пакет Microsoft Store), в настоящий реестр не попадает
/// (см. CLAUDE.md); Планировщик — отдельная служба, его это не касается.
/// </summary>
public static class Autostart
{
    public const string TrayArgument = "--tray";
    public const string ShortcutName = "YTM Bar.lnk";
    public const string TaskName = "YTM Bar";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "YtmBar";
    private const string ApprovedRunKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ApprovedFolderKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";
    private static readonly byte[] ApprovedValue = [2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
    private const int TaskCreateOrUpdate = 6;
    private const int TaskLogonInteractiveToken = 3;

    private static string ShortcutPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), ShortcutName);

    /// <summary>Автозапуск уже настроен: заданием или ярлыком (его мог поставить установщик).</summary>
    public static bool IsEnabled() => File.Exists(ShortcutPath) || ReadTask() is not null;

    public static void Apply(bool enabled)
    {
        try
        {
            var exe = Environment.ProcessPath;
            RemoveOldRunEntry(exe);
            var task = ReadTask();
            var shortcut = ReadShortcutTarget(ShortcutPath);
            if (!enabled)
            {
                // Убираем только своё: portable-версия с выключенным автозапуском не должна стирать
                // автозапуск установленной (запись 30.10.2026 — стёрла).
                if (task is not null && ShouldRemove(task.Exe, exe))
                    DeleteTask();
                if (shortcut is not null && ShouldRemove(shortcut, exe))
                    DeleteShortcut();
                return;
            }
            if (string.IsNullOrEmpty(exe))
            {
                Log.Warn("Не удалось узнать путь к программе для автозапуска");
                return;
            }
            // Выключено в Windows: выбор человека, его снимает только галочка в меню (Unblock).
            if (IsBlockedByWindows())
                return;
            // Сборка разработчика (bin\Debug, bin\Release, dist\app) не перехватывает рабочий автозапуск установленной
            // или portable-версии: эти папки пересобираются и стираются, и Windows запускала бы пустое место.
            var current = task?.Exe ?? shortcut;
            if (current is not null && !current.Equals(exe, StringComparison.OrdinalIgnoreCase) && File.Exists(current)
                && IsBuildFolder(exe))
                return;
            // Путь переписывается при каждом запуске: если программу перенесли, автозапуск не сломается.
            if (TryWriteTask(exe, task))
            {
                if (shortcut is not null)
                    DeleteShortcut();
                return;
            }
            if (!exe.Equals(shortcut, StringComparison.OrdinalIgnoreCase))
                WriteShortcut(ShortcutPath, exe);
            Approve();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException or COMException)
        {
            Log.Error("Не удалось настроить автозапуск", ex);
        }
    }

    private static bool TryWriteTask(string exe, ScheduledTask? current)
    {
        try
        {
            var user = WindowsIdentity.GetCurrent().User?.Value ?? throw new InvalidOperationException("Нет SID пользователя");
            var xml = TaskXml(exe, user);
            if (current is not null && exe.Equals(current.Exe, StringComparison.OrdinalIgnoreCase) && current.Stamp == TaskStamp(xml))
                return true;
            WithScheduler(folder => folder.RegisterTask(TaskName, WithStamp(xml), TaskCreateOrUpdate, null, null,
                TaskLogonInteractiveToken, null));
            Log.Info("Автозапуск: задание Планировщика записано");
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException or COMException
            or InvalidOperationException)
        {
            Log.Warn($"Задание Планировщика не создано, автозапуск через ярлык: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Задание при входе этого пользователя, с обычным приоритетом: по умолчанию у заданий пониженный, и браузер с
    /// музыкой работал бы хуже. Без ограничения времени и с работой от батареи, иначе Windows закрывала бы программу.
    /// </summary>
    public static string TaskXml(string exe, string userSid)
    {
        var folder = SecurityElement.Escape(Path.GetDirectoryName(exe) ?? "");
        return $"""
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Description>YTM Bar в трее при входе в Windows</Description>
              </RegistrationInfo>
              <Triggers>
                <LogonTrigger>
                  <Enabled>true</Enabled>
                  <UserId>{userSid}</UserId>
                </LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{userSid}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>LeastPrivilege</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>4</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>{SecurityElement.Escape(exe)}</Command>
                  <Arguments>{TrayArgument}</Arguments>
                  <WorkingDirectory>{folder}</WorkingDirectory>
                </Exec>
              </Actions>
            </Task>
            """;
    }

    private const string StampAnchor = "<RegistrationInfo>";

    /// <summary>
    /// Отпечаток задания: меняется вместе с <see cref="TaskXml"/>, и уже установленные копии получают новое задание. Сам XML
    /// сравнить нельзя: Планировщик возвращает его переписанным по-своему.
    /// </summary>
    public static string TaskStamp(string xml) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(xml.ReplaceLineEndings("\n").ToUpperInvariant())))[..16];

    /// <summary>Задание с отпечатком в поле «Версия».</summary>
    public static string WithStamp(string xml) => xml.Replace(StampAnchor, $"{StampAnchor}<Version>{TaskStamp(xml)}</Version>");

    /// <summary>Планировщик ответил «такого задания нет», а не сломался.</summary>
    public static bool IsTaskMissing(Exception error) => error.HResult is unchecked((int)0x80070002) or unchecked((int)0x80070003);

    private sealed record ScheduledTask(string Exe, bool Enabled, string Stamp);

    private static string _lastTaskError = "";

    // Сбой Планировщика — не «задания нет»: выключенный автозапуск остался бы включённым молча. Одинаковый сбой пишется один раз.
    private static void ReportTaskError(Exception error)
    {
        var text = $"{error.GetType().Name} 0x{error.HResult:X8} {error.Message}";
        if (text == _lastTaskError)
            return;
        _lastTaskError = text;
        Log.Error($"Планировщик не ответил, есть ли задание автозапуска: {text}");
    }

    /// <summary>Наше задание; null — его нет или Планировщик недоступен (второе видно в журнале).</summary>
    private static ScheduledTask? ReadTask()
    {
        try
        {
            return WithScheduler(folder =>
            {
                dynamic task = folder.GetTask(TaskName);
                string path = task.Definition.Actions.Item(1).Path;
                bool taskEnabled = task.Enabled;
                string? stamp = task.Definition.RegistrationInfo.Version;
                return new ScheduledTask(path, taskEnabled, stamp ?? "");
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException)
        {
            // Задания нет: обычный случай, в журнал не пишем.
            if (!IsTaskMissing(ex))
                ReportTaskError(ex);
            return null;
        }
    }

    private static void DeleteTask() => WithScheduler(folder =>
    {
        folder.DeleteTask(TaskName, 0);
        return 0;
    });

    private static T WithScheduler<T>(Func<dynamic, T> use)
    {
        var type = Type.GetTypeFromProgID("Schedule.Service") ?? throw new COMException("Нет Schedule.Service");
        dynamic service = Activator.CreateInstance(type)!;
        try
        {
            service.Connect();
            return use(service.GetFolder(@"\"));
        }
        finally
        {
            Marshal.FinalReleaseComObject(service);
        }
    }

    // Запись Run от версий до 31.10.2026: своя или на удалённый exe убирается вместе с её отметкой,
    // иначе при удалении автозапуска программа всё равно числилась бы в нём.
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

    // Вместе с отметкой: иначе выключение из диспетчера задач (03) не дало бы включить снова из меню.
    private static void DeleteShortcut()
    {
        File.Delete(ShortcutPath);
        DeleteValue(ApprovedFolderKey, ShortcutName);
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

    /// <summary>Автозапуск выключен в Windows: задание — в Планировщике, ярлык — в диспетчере задач или «Параметрах».</summary>
    public static bool IsBlockedByWindows()
    {
        if (ReadTask() is { Enabled: false })
            return true;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(ApprovedFolderKey);
            return IsDisabledMark(key?.GetValue(ShortcutName) as byte[]);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            return false;
        }
    }

    /// <summary>Снять запрет Windows: человек сам включил автозапуск в меню программы.</summary>
    public static void Unblock()
    {
        try
        {
            if (ReadTask() is { Enabled: false })
                WithScheduler(folder =>
                {
                    folder.GetTask(TaskName).Enabled = true;
                    return 0;
                });
            DeleteValue(ApprovedFolderKey, ShortcutName);
            Apply(true);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException or COMException)
        {
            Log.Error("Не удалось включить автозапуск", ex);
        }
    }

    /// <summary>
    /// Повторный запуск просит уже работающую копию показать окно, кроме запуска в трей: остаток прежнего автозапуска
    /// (ярлык рядом с заданием) не должен открывать окно сам.
    /// </summary>
    public static bool AsksToShowWindow(IEnumerable<string> args) => !args.Contains(TrayArgument);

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
