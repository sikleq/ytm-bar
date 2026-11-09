namespace YtmBar.Core;

public enum SleepChoice
{
    Off,
    Minutes15,
    Minutes30,
    Minutes60,
    /// <summary>Пауза, когда текущая песня закончится.</summary>
    EndOfTrack,
}

/// <summary>
/// Таймер сна: через выбранное время или после текущей песни музыка встаёт на паузу. Между запусками не сохраняется:
/// забытый таймер не должен остановить музыку завтра.
/// </summary>
public sealed class SleepTimer
{
    private DateTime _deadline;
    private string _videoId = "";

    public SleepChoice Choice { get; private set; }

    public event EventHandler? Changed;

    public static TimeSpan? Length(SleepChoice choice) => choice switch
    {
        SleepChoice.Minutes15 => TimeSpan.FromMinutes(15),
        SleepChoice.Minutes30 => TimeSpan.FromMinutes(30),
        SleepChoice.Minutes60 => TimeSpan.FromMinutes(60),
        _ => null,
    };

    /// <param name="videoId">Песня, которая играет сейчас: «до конца песни» ждёт её смены.</param>
    public void Set(SleepChoice choice, DateTime now, string videoId)
    {
        Choice = choice;
        _deadline = now + (Length(choice) ?? TimeSpan.Zero);
        _videoId = videoId;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Сколько осталось у таймера на время; у остальных вариантов — null.</summary>
    public TimeSpan? Remaining(DateTime now) =>
        Length(Choice) is null ? null : _deadline > now ? _deadline - now : TimeSpan.Zero;

    /// <summary>Пора ставить паузу. Отвечает «да» один раз и выключается.</summary>
    public bool Due(DateTime now, string videoId)
    {
        var due = Choice switch
        {
            SleepChoice.Off => false,
            // Песни ещё не было, когда таймер включили: ждём конца первой, которая заиграет.
            SleepChoice.EndOfTrack when _videoId.Length == 0 => Adopt(videoId),
            SleepChoice.EndOfTrack => videoId.Length > 0 && videoId != _videoId,
            _ => now >= _deadline,
        };
        if (due)
            Set(SleepChoice.Off, now, "");
        return due;
    }

    private bool Adopt(string videoId)
    {
        _videoId = videoId;
        return false;
    }
}
