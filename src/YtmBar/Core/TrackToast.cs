namespace YtmBar.Core;

/// <summary>
/// Когда показывать карточку новой песни над панелью (12.11.2026): заиграла другая песня, а не та же после паузы, не песня,
/// которую программа восстанавливает при запуске, и не пока человек смотрит на сам плеер. Окно карточки — Shell/TrackToastWindow.
/// </summary>
public static class TrackToast
{
    public const int MinSeconds = 2;
    public const int MaxSeconds = 15;

    /// <param name="lastShown">Песня, о которой карточка уже была (или с которой программа запустилась).</param>
    /// <param name="playerOpen">Всплывающий плеер или окно программы на виду: песню и так видно.</param>
    /// <param name="quiet">Windows просит не беспокоить: игра или видео во весь экран, презентация, «Не беспокоить».</param>
    public static bool ShouldShow(AppSettings settings, PlayerState state, SeenSong? lastShown, bool playerOpen, bool quiet) =>
        settings.TrackToast
        && state is { HasTrack: true, Playing: true, Restoring: false }
        && lastShown is not null
        && !lastShown.IsSame(state)
        && !playerOpen
        && !quiet;

    public static TimeSpan Duration(AppSettings settings) => TimeSpan.FromSeconds(Math.Clamp(settings.TrackToastSeconds, MinSeconds, MaxSeconds));
}

/// <summary>
/// Песня, о которой уже знаем. У трека и его клипа на YouTube Music разные videoId: «Показать клип» меняет номер,
/// а песня та же (12.11.2026 карточка всплывала за мини-экраном). Поэтому та же песня — тот же номер или те же название и исполнитель.
/// </summary>
public sealed record SeenSong(string VideoId, string Title, string Artist)
{
    public static SeenSong Of(PlayerState state) => new(state.VideoId, state.Title, state.Artist);

    public bool IsSame(PlayerState state) =>
        state.VideoId == VideoId
        || (Title.Trim().Length > 0
            && string.Equals(state.Title.Trim(), Title.Trim(), StringComparison.OrdinalIgnoreCase)
            && string.Equals(state.Artist.Trim(), Artist.Trim(), StringComparison.OrdinalIgnoreCase));
}
