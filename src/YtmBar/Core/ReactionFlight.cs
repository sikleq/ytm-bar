namespace YtmBar.Core;

public enum FlightEase
{
    None,
    Out,
    In,
    Pop,
}

public readonly record struct FlightFrame(double Ms, double Value, FlightEase Ease = FlightEase.None);

/// <summary>
/// Полёт значка отметки: сердце или грустное лицо появляется в блоке визуализатора,
/// потом улетает вверх за его край и растворяется. Смещения в dip от центра блока, вверх со знаком минус.
/// </summary>
public sealed record ReactionFlight(
    IReadOnlyList<FlightFrame> Opacity,
    IReadOnlyList<FlightFrame> Scale,
    IReadOnlyList<FlightFrame> X,
    IReadOnlyList<FlightFrame> Y)
{
    public const double DurationMs = 2200;

    /// <summary>Когда значок отрывается от блока.</summary>
    public const double TakeoffMs = 1100;

    /// <summary>На сколько значок поднимается над центром блока.</summary>
    public const double RiseDip = 104;

    /// <summary>Запас над блоком, чтобы подросший значок не обрезался краем окна полёта.</summary>
    public const double HeadroomDip = RiseDip + 40;

    public static ReactionFlight For(bool liked) => liked ? Heart : Sad;

    // Сердце бьётся дважды на месте, потом всплывает, покачиваясь и подрастая.
    private static readonly ReactionFlight Heart = new(
        Opacity: [new(0, 0), new(120, 1, FlightEase.Out), new(1500, 1), new(DurationMs, 0, FlightEase.In)],
        Scale:
        [
            new(0, 0.3), new(260, 1.15, FlightEase.Pop), new(420, 1, FlightEase.Out), new(650, 1),
            new(800, 1.18, FlightEase.Out), new(1000, 1, FlightEase.In), new(TakeoffMs, 1), new(DurationMs, 1.5, FlightEase.Out),
        ],
        X:
        [
            new(0, 0), new(TakeoffMs, 0), new(1400, 7, FlightEase.Out), new(1750, -6, FlightEase.Out), new(DurationMs, 4, FlightEase.Out),
        ],
        Y: [new(0, 0), new(TakeoffMs, 0), new(DurationMs, -RiseDip, FlightEase.In)]);

    // Лицо мотает головой, потом уплывает вверх, уменьшаясь.
    private static readonly ReactionFlight Sad = new(
        Opacity: [new(0, 0), new(120, 1, FlightEase.Out), new(1400, 1), new(DurationMs, 0, FlightEase.In)],
        Scale: [new(0, 0.7), new(240, 1, FlightEase.Pop), new(TakeoffMs, 1), new(DurationMs, 0.6, FlightEase.In)],
        X:
        [
            new(0, 0), new(240, 0), new(360, -3, FlightEase.Out), new(500, 3, FlightEase.Out),
            new(640, -2, FlightEase.Out), new(780, 0, FlightEase.Out),
        ],
        Y: [new(0, 0), new(TakeoffMs, 0), new(DurationMs, -RiseDip * 0.7, FlightEase.In)]);
}
