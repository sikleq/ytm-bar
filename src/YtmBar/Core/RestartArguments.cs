using System.Globalization;

namespace YtmBar.Core;

/// <summary>
/// Что ещё передать новой копии при самоперезапуске: громкость до затихания и остаток таймера сна. Без этого музыка после сбоя
/// осталась бы тихой, а забытый таймером сна плеер играл бы до утра.
/// </summary>
public static class RestartArguments
{
    private const string VolumePrefix = "--resume-volume=";
    private const string SleepPrefix = "--resume-sleep=";

    /// <returns>Аргументы с пробелом впереди или пустая строка.</returns>
    public static string Format(int? volume, SleepTimer timer, DateTime now)
    {
        var text = volume is { } v ? $" {VolumePrefix}{v.ToString(CultureInfo.InvariantCulture)}" : "";
        var amount = timer.Choice switch
        {
            SleepChoice.Minutes => (int)Math.Ceiling((timer.Remaining(now) ?? TimeSpan.Zero).TotalMinutes),
            SleepChoice.Tracks => timer.TracksLeft ?? 0,
            _ => 0,
        };
        return amount > 0 ? $"{text} {SleepPrefix}{timer.Choice}:{amount.ToString(CultureInfo.InvariantCulture)}" : text;
    }

    /// <summary>Те же аргументы ещё раз: копия перезапускается, не успев ими воспользоваться.</summary>
    public static string Again(IEnumerable<string> args) =>
        string.Concat(args.Where(a => a.StartsWith(VolumePrefix, StringComparison.Ordinal) || a.StartsWith(SleepPrefix, StringComparison.Ordinal))
            .Select(a => " " + a));

    public static int? Volume(IEnumerable<string> args) =>
        Number(Value(args, VolumePrefix)) is { } volume and >= 0 and <= 100 ? volume : null;

    public static (SleepChoice Choice, int Amount)? Sleep(IEnumerable<string> args)
    {
        var parts = Value(args, SleepPrefix).Split(':');
        if (parts.Length != 2 || Number(parts[1]) is not { } amount || amount <= 0)
            return null;
        return parts[0] switch
        {
            nameof(SleepChoice.Minutes) => (SleepChoice.Minutes, amount),
            nameof(SleepChoice.Tracks) => (SleepChoice.Tracks, amount),
            _ => null,
        };
    }

    private static string Value(IEnumerable<string> args, string prefix) =>
        args.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..] ?? "";

    private static int? Number(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
}
