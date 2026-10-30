namespace YtmBar.Core;

public static class TimeText
{
    /// <summary>Секунды как на сайте: 0:07, 3:45, 1:02:03.</summary>
    public static string Format(int seconds)
    {
        if (seconds < 0)
            seconds = 0;
        var t = TimeSpan.FromSeconds(seconds);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }
}
