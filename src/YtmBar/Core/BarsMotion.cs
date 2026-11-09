namespace YtmBar.Core;

/// <summary>
/// Движение полос визуализатора по времени кадра. Подъём почти мгновенный, спад с ускорением, как у падающего предмета
/// (приём из cava): плавное «тающее» опускание делало полоски вялыми. Над каждой полосой — пик: держится на месте
/// <see cref="PeakHoldSeconds"/> и падает медленнее полосы (классический анализатор).
/// </summary>
public sealed class BarsMotion
{
    /// <summary>Доля пути до цели за 1/60 секунды при подъёме.</summary>
    public const double AttackPerFrame = 0.7;
    /// <summary>Ускорение спада полосы: полная высота падает за ~0,6 с.</summary>
    public const double Gravity = 5.5;
    public const double PeakHoldSeconds = 0.45;
    public const double PeakGravity = 2.2;
    private const double ReferenceFrame = 1.0 / 60;
    private const double SettledDelta = 0.004;

    private double[] _levels = [];
    private double[] _speeds = [];
    private double[] _peaks = [];
    private double[] _peakHolds = [];
    private double[] _peakSpeeds = [];

    public ReadOnlySpan<double> Levels => _levels;
    public ReadOnlySpan<double> Peaks => _peaks;
    public int Count => _levels.Length;

    public void Resize(int count, double rest)
    {
        if (count == _levels.Length)
            return;
        _levels = Enumerable.Repeat(rest, count).ToArray();
        _peaks = Enumerable.Repeat(rest, count).ToArray();
        _speeds = new double[count];
        _peakHolds = new double[count];
        _peakSpeeds = new double[count];
    }

    /// <returns>true, если всё уже стоит на целях (можно останавливать кадры).</returns>
    public bool Step(ReadOnlySpan<double> targets, double seconds)
    {
        seconds = Math.Clamp(seconds, 0, 0.1);
        var attack = 1 - Math.Pow(1 - AttackPerFrame, seconds / ReferenceFrame);
        var settled = true;
        for (var i = 0; i < _levels.Length; i++)
        {
            var target = Math.Clamp(targets[i], 0, 1);
            if (target >= _levels[i])
            {
                _levels[i] += (target - _levels[i]) * attack;
                _speeds[i] = 0;
            }
            else
            {
                _speeds[i] += Gravity * seconds;
                _levels[i] = Math.Max(target, _levels[i] - _speeds[i] * seconds);
            }
            StepPeak(i, seconds);
            settled &= Math.Abs(_levels[i] - target) < SettledDelta && Math.Abs(_peaks[i] - _levels[i]) < SettledDelta;
        }
        return settled;
    }

    private void StepPeak(int i, double seconds)
    {
        if (_levels[i] >= _peaks[i])
        {
            _peaks[i] = _levels[i];
            _peakHolds[i] = PeakHoldSeconds;
            _peakSpeeds[i] = 0;
            return;
        }
        if (_peakHolds[i] > 0)
        {
            _peakHolds[i] -= seconds;
            return;
        }
        _peakSpeeds[i] += PeakGravity * seconds;
        _peaks[i] = Math.Max(_levels[i], _peaks[i] - _peakSpeeds[i] * seconds);
    }

    /// <summary>
    /// Сглаживание «как у Monstercat»: громкая полоса приподнимает соседей, и каждая следующая тише в <paramref name="falloff"/> раз.
    /// Из частокола получаются плавные холмы.
    /// </summary>
    public static void Spread(Span<double> levels, double falloff = 1.6)
    {
        // Проход слева направо и обратно: каждой полосе достаётся максимум из «склонов» всех остальных.
        for (var i = 1; i < levels.Length; i++)
            levels[i] = Math.Max(levels[i], levels[i - 1] / falloff);
        for (var i = levels.Length - 2; i >= 0; i--)
            levels[i] = Math.Max(levels[i], levels[i + 1] / falloff);
    }
}

/// <summary>Отрезок звука для осциллографа: начинается с подъёма через ноль, чтобы линия стояла, а не бежала.</summary>
public static class Waveform
{
    /// <summary>
    /// Берёт из <paramref name="samples"/> (старые → новые) окно в <paramref name="window"/> отсчётов от первого подъёма через ноль
    /// и сжимает его в <paramref name="points"/> (среднее по кусочкам).
    /// </summary>
    /// <returns>Самый большой размах в окне (0, если тишина).</returns>
    public static double Triggered(ReadOnlySpan<float> samples, int window, Span<double> points)
    {
        if (points.Length == 0 || samples.Length == 0)
            return 0;
        window = Math.Min(window, samples.Length);
        var start = 0;
        for (var i = 1; i + window <= samples.Length; i++)
            if (samples[i - 1] < 0 && samples[i] >= 0)
            {
                start = i;
                break;
            }
        var peak = 0.0;
        for (var p = 0; p < points.Length; p++)
        {
            var from = start + p * window / points.Length;
            var to = Math.Max(from + 1, start + (p + 1) * window / points.Length);
            var sum = 0.0;
            for (var i = from; i < to; i++)
                sum += samples[i];
            points[p] = sum / (to - from);
            peak = Math.Max(peak, Math.Abs(points[p]));
        }
        return peak;
    }
}
