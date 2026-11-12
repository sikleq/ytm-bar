using System.Runtime.CompilerServices;
using YtmBar.Core;

namespace YtmBar.Tests;

internal static class TestSetup
{
    // Тесты специально подсовывают битые файлы: их предупреждения не должны попадать в журнал приложения.
    [ModuleInitializer]
    internal static void RedirectLog()
    {
        Log.RedirectTo(Path.Combine(Path.GetTempPath(), "ytmbar-tests", "log.txt"));
        AppDomain.CurrentDomain.ProcessExit += (_, _) => TestFiles.Clean();
    }
}

// Временные файлы тестов: одна папка на прогон, удаляется при выходе (раньше в %TEMP% копились сотни файлов).
internal static class TestFiles
{
    internal static readonly string Root = Path.Combine(Path.GetTempPath(), "ytmbar-tests", "run-" + Environment.ProcessId);

    internal static string File(string prefix, string extension = ".json")
    {
        Directory.CreateDirectory(Root);
        return Path.Combine(Root, prefix + "-" + Guid.NewGuid().ToString("N") + extension);
    }

    internal static string Dir(string prefix)
    {
        var dir = Path.Combine(Root, prefix + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    internal static void Clean()
    {
        try
        {
            if (Directory.Exists(Root))
                Directory.Delete(Root, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
