namespace YtmBar.Core;

/// <summary>Что видно о панели задач без UI Automation. Изменилось — кнопки могли переехать.</summary>
/// <param name="Windows">Сумма по окнам с кнопкой на панели, см. <see cref="TaskbarWindows"/>.</param>
public readonly record struct TaskbarShape(long Handle, int Left, int Top, int Right, int Bottom, int TrayLeft, uint Dpi, long Windows);

/// <summary>Какие окна дают кнопку на панели и как сложить их в одно число.</summary>
public static class TaskbarWindows
{
    public const long ExToolWindow = 0x80;
    public const long ExAppWindow = 0x40000;

    public static bool HasButton(bool visible, long exStyle, bool owned)
    {
        if (!visible)
            return false;
        if ((exStyle & ExAppWindow) != 0)
            return true;
        return (exStyle & ExToolWindow) == 0 && !owned;
    }

    /// <summary>Слагаемое одного окна. Сумма не зависит от порядка: окна перечисляются по глубине, а она меняется при каждом переключении.</summary>
    public static long Term(long hwnd, bool cloaked) => unchecked((hwnd * -7046029254386353131L) ^ (cloaked ? 1L : 0L));
}

/// <summary>
/// Когда обходить панель задач. Каждый обход оставляет память: 0,5 КБ в программе и 2–3 КБ в Проводнике (замеры 03.11.2026),
/// причём и в тех вариантах запроса, что пробовались. Поэтому обход идёт, только когда панель изменилась, и редко для подстраховки:
/// закрепление значка окон не меняет. Обход, которому нельзя верить, не считается: следующий будет сразу.
/// </summary>
public sealed class TaskbarWalkSchedule
{
    public static readonly TimeSpan Fallback = TimeSpan.FromSeconds(15);

    // Кнопки съезжают с анимацией, первый обход застаёт их в пути.
    public const int WalksAfterChange = 3;

    private TaskbarShape? _shape;
    private int _walksLeft;
    private DateTime? _lastWalk;

    public bool ShouldWalk(TaskbarShape shape, DateTime now)
    {
        if (shape != _shape)
        {
            _shape = shape;
            _walksLeft = WalksAfterChange;
        }
        return _walksLeft > 0 || _lastWalk is not { } last || now - last >= Fallback;
    }

    public void Walked(DateTime now)
    {
        _walksLeft = Math.Max(0, _walksLeft - 1);
        _lastWalk = now;
    }
}
