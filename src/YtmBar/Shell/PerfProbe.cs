using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace YtmBar.Shell;

/// <summary>
/// Замер нагрузки изнутри (только для проверок): переменная окружения YTMBAR_PERF — путь к файлу отчёта.
/// Раз в 10 с пишет процессор программы в процентах ядра и в тактах (такты не зависят от частоты процессора, проценты скачут
/// вдвое при той же работе), такты самых занятых потоков, сколько раз пересчитывалась раскладка
/// и сколько кадров нарисовали полоски и лава. Без переменной не делает ничего.
/// </summary>
public static partial class PerfProbe
{
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(10);
    private static readonly Stopwatch Clock = new();
    private static string? _file;
    private static DispatcherTimer? _timer;
    private static TimeSpan _lastCpu;
    private static ulong _lastCycles;
    private static Dictionary<int, ulong> _lastThreads = [];
    private static int _layouts;
    public static int BarsFrames;
    public static int LavaFrames;

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryProcessCycleTime(IntPtr process, out ulong cycles);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr OpenThread(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int id);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);

    private const uint ThreadQueryLimitedInformation = 0x0800;

    public static void Start(Window window)
    {
        _file = Environment.GetEnvironmentVariable("YTMBAR_PERF");
        if (string.IsNullOrEmpty(_file) || _timer is not null)
            return;
        window.LayoutUpdated += (_, _) => _layouts++;
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = Period };
        _timer.Tick += (_, _) => Report();
        Snapshot();
        _timer.Start();
    }

    private static ulong Cycles()
    {
        QueryProcessCycleTime(Process.GetCurrentProcess().Handle, out var cycles);
        return cycles;
    }

    private static Dictionary<int, ulong> Threads()
    {
        var result = new Dictionary<int, ulong>();
        foreach (ProcessThread t in Process.GetCurrentProcess().Threads)
        {
            var handle = OpenThread(ThreadQueryLimitedInformation, false, t.Id);
            if (handle == IntPtr.Zero)
                continue;
            if (QueryThreadCycleTime(handle, out var cycles))
                result[t.Id] = cycles;
            CloseHandle(handle);
        }
        return result;
    }

    private static void Snapshot()
    {
        _lastCpu = Process.GetCurrentProcess().TotalProcessorTime;
        _lastCycles = Cycles();
        _lastThreads = Threads();
        _layouts = 0;
        BarsFrames = 0;
        LavaFrames = 0;
        Clock.Restart();
    }

    private static void Report()
    {
        var seconds = Clock.Elapsed.TotalSeconds;
        var cpu = Process.GetCurrentProcess().TotalProcessorTime;
        var cycles = Cycles();
        var busy = Threads()
            .Select(t => (t.Key, Cycles: (double)(t.Value - _lastThreads.GetValueOrDefault(t.Key))))
            .OrderByDescending(t => t.Cycles).Take(4)
            .Select(t => $"{t.Key}:{t.Cycles / seconds / 1e6:0}");
        var line = $"{DateTime.Now:HH:mm:ss} cpu {(cpu - _lastCpu).TotalMilliseconds / seconds / 10:0.00} Mcyc/s {(cycles - _lastCycles) / seconds / 1e6:0} " +
            $"threads {string.Join(' ', busy)} layouts/s {_layouts / seconds:0.0} bars/s {BarsFrames / seconds:0.0} lava/s {LavaFrames / seconds:0.0}";
        try
        {
            File.AppendAllText(_file!, line + Environment.NewLine);
        }
        catch (IOException)
        {
            // файл занят: строка пропадает, замер идёт дальше
        }
        Snapshot();
    }
}
