namespace YtmBar.Core;

public enum SleepChoice
{
    Off,
    /// <summary>Пауза через заданное число минут.</summary>
    Minutes,
    /// <summary>Пауза, когда закончится заданное число песен (1 — текущая).</summary>
    Tracks,
}

/// <summary>
/// Таймер сна: через выбранное время или после нескольких песен музыка встаёт на паузу. Между запусками не сохраняется:
/// забытый таймер не должен остановить музыку завтра.
/// </summary>
public sealed class SleepTimer
{
    public const int MaxMinutes = 12 * 60;
    public const int MaxTracks = 50;

    public const int MinFadeSeconds = 5;
    public const int MaxFadeSeconds = 60;

    private DateTime _deadline;
    private SeenSong _song = new("", "", "");
    private int _tracksLeft;

    public SleepChoice Choice { get; private set; }

    /// <summary>Минуты или песни, с которыми таймер включили.</summary>
    public int Amount { get; private set; }

    public event EventHandler? Changed;

    /// <param name="amount">Минуты (1–720) или песни (1–50); вне пределов — ближайший предел.</param>
    /// <param name="videoId">Песня, которая играет сейчас: счёт песен ждёт её смены.</param>
    public void Set(SleepChoice choice, int amount, DateTime now, string videoId)
    {
        Choice = choice;
        Amount = choice switch
        {
            SleepChoice.Minutes => Math.Clamp(amount, 1, MaxMinutes),
            SleepChoice.Tracks => Math.Clamp(amount, 1, MaxTracks),
            _ => 0,
        };
        _deadline = choice == SleepChoice.Minutes ? now.AddMinutes(Amount) : now;
        _tracksLeft = choice == SleepChoice.Tracks ? Amount : 0;
        _song = new SeenSong(videoId, "", "");
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Stop(DateTime now) => Set(SleepChoice.Off, 0, now, "");

    /// <summary>Сколько осталось у таймера на время; у остальных вариантов — null.</summary>
    public TimeSpan? Remaining(DateTime now) =>
        Choice != SleepChoice.Minutes ? null : _deadline > now ? _deadline - now : TimeSpan.Zero;

    /// <summary>Сколько песен осталось доиграть (вместе с текущей); не счёт песен — null.</summary>
    public int? TracksLeft => Choice == SleepChoice.Tracks ? _tracksLeft : null;

    /// <summary>
    /// Громкость при затихании: доля от прежней (1 — не трогать). Только у таймера на время, в последние <paramref name="seconds"/> (5–60).
    /// </summary>
    public double FadeShare(DateTime now, int seconds)
    {
        var length = Math.Clamp(seconds, MinFadeSeconds, MaxFadeSeconds);
        return Remaining(now) is { } left && left.TotalSeconds < length ? Math.Clamp(left.TotalSeconds / length, 0, 1) : 1;
    }

    /// <summary>Пора ставить паузу. Отвечает «да» один раз и выключается.</summary>
    public bool Due(DateTime now, string videoId) => Due(now, new SeenSong(videoId, "", ""));

    /// <summary>То же с названием: трек и его клип (у них разные videoId) — одна песня.</summary>
    public bool Due(DateTime now, SeenSong song)
    {
        var due = Choice switch
        {
            SleepChoice.Off => false,
            SleepChoice.Minutes => now >= _deadline,
            _ => CountTrack(song),
        };
        if (due)
            Stop(now);
        return due;
    }

    // Песни ещё не было, когда таймер включили: счёт идёт с той, что заиграет первой.
    private bool CountTrack(SeenSong song)
    {
        if (song.VideoId.Length == 0)
            return false;
        var previous = _song;
        _song = song;
        if (song.IsSame(previous))
            return false;
        var first = previous.VideoId.Length == 0;
        if (first)
            return false;
        _tracksLeft--;
        if (_tracksLeft > 0)
            Changed?.Invoke(this, EventArgs.Empty);
        return _tracksLeft <= 0;
    }
}
