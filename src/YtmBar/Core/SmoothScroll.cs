namespace YtmBar.Core;

/// <summary>Один кадр плавной прокрутки: четверть пути до цели. Цель зажимается в текущие границы: содержимое могло стать короче.</summary>
public static class SmoothScroll
{
    private const double Share = 0.25;
    private const double Near = 0.5;

    /// <returns>Куда прокрутить, цель с учётом границ и дошли ли.</returns>
    public static (double Offset, double Target, bool Done) Step(double offset, double target, double maxOffset)
    {
        var reachable = Math.Clamp(target, 0, Math.Max(0, maxOffset));
        var left = reachable - offset;
        return Math.Abs(left) < Near ? (reachable, reachable, true) : (offset + left * Share, reachable, false);
    }
}
