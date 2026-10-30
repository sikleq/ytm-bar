using System.Runtime.CompilerServices;
using YtmBar.Core;

namespace YtmBar.Tests;

internal static class TestSetup
{
    // Тесты специально подсовывают битые файлы: их предупреждения не должны попадать в журнал приложения.
    [ModuleInitializer]
    internal static void RedirectLog() =>
        Log.RedirectTo(Path.Combine(Path.GetTempPath(), "ytmbar-tests", "log.txt"));
}
