namespace YtmBar.Core;

/// <summary>Искра: место в долях блока (x слева направо, y снизу вверх), скорость вверх, прожитое и отпущенное время.</summary>
public readonly record struct Spark(double X, double Y, double Speed, double Age, double Life, double Size)
{
    /// <summary>1 у только что родившейся, 0 у догоревшей.</summary>
    public double Glow => Math.Clamp(1 - Age / Life, 0, 1);
}

/// <summary>
/// Стиль «Искры»: с полос взлетают точки и гаснут на лету. Чем громче полоса и чем резче она подскочила, тем чаще и выше искры.
/// Чистая модель без рисования, случайность передаётся снаружи (в тестах — с постоянным зерном).
/// </summary>
public sealed class Sparks(Random random)
{
    /// <summary>Больше этого искр не бывает: на узком блоке их иначе набиралось бы сотни.</summary>
    public const int MaxCount = 120;
    /// <summary>Искр в секунду с одной полосы на полной громкости.</summary>
    public const double PerBandPerSecond = 6;
    /// <summary>Подскок полосы на всю высоту добавляет столько искр сразу.</summary>
    public const double BurstPerJump = 3;
    private const double MinLevel = 0.15;
    private const double Drag = 1.6;

    private readonly List<Spark> _sparks = [];
    private double[] _previous = [];

    public IReadOnlyList<Spark> Items => _sparks;

    public void Step(ReadOnlySpan<double> levels, double seconds)
    {
        seconds = Math.Clamp(seconds, 0, 0.1);
        for (var i = _sparks.Count - 1; i >= 0; i--)
        {
            var s = _sparks[i];
            var age = s.Age + seconds;
            if (age >= s.Life || s.Y > 1.1)
            {
                _sparks.RemoveAt(i);
                continue;
            }
            // Летит вверх и тормозит, как искра от костра.
            var speed = s.Speed * Math.Exp(-Drag * seconds);
            _sparks[i] = s with { Y = s.Y + speed * seconds, Speed = speed, Age = age };
        }
        if (_previous.Length != levels.Length)
            _previous = levels.ToArray();
        for (var b = 0; b < levels.Length; b++)
        {
            var level = levels[b];
            var jump = Math.Max(0, level - _previous[b]);
            _previous[b] = level;
            if (level < MinLevel)
                continue;
            var expected = PerBandPerSecond * level * level * seconds + BurstPerJump * jump;
            while (expected > 0 && _sparks.Count < MaxCount)
            {
                if (random.NextDouble() >= Math.Min(1, expected))
                    break;
                expected -= 1;
                _sparks.Add(Born(b, levels.Length, level));
            }
        }
    }

    private Spark Born(int band, int bands, double level) => new(
        X: (band + random.NextDouble()) / bands,
        Y: level * (0.25 + 0.2 * random.NextDouble()),
        Speed: 0.6 + 1.6 * level * random.NextDouble(),
        Age: 0,
        Life: 0.45 + 0.6 * random.NextDouble(),
        Size: 1.2 + random.NextDouble());

    public void Clear()
    {
        _sparks.Clear();
        Array.Clear(_previous);
    }
}
