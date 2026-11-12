using YtmBar.Core;

namespace YtmBar.Tests;

// Карточка новой песни над панелью (12.11.2026): только на смене играющей песни и когда Windows не просит тишины.
public sealed class TrackToastTests
{
    private static readonly AppSettings On = new() { TrackToast = true };

    private static PlayerState Song(string id, bool playing = true, bool restoring = false) =>
        PlayerState.Empty with { VideoId = id, Title = "Песня " + id, Artist = "Исполнитель", Playing = playing, Restoring = restoring };

    private static SeenSong Seen(string id) => SeenSong.Of(Song(id));

    [Fact]
    public void Shows_WhenAnotherSongPlays() =>
        Assert.True(TrackToast.ShouldShow(On, Song("bbbbbbbbbbb"), Seen("aaaaaaaaaaa"), playerOpen: false, quiet: false));

    [Fact]
    public void Hidden_ForTheSameSongAfterPause() =>
        Assert.False(TrackToast.ShouldShow(On, Song("aaaaaaaaaaa"), Seen("aaaaaaaaaaa"), false, false));

    // «Показать клип»: сайт меняет трек на клип с другим videoId, название и исполнитель те же (12.11.2026 карточка всплывала за мини-экраном).
    [Fact]
    public void Hidden_WhenTrackSwitchesToItsClip()
    {
        var clip = Song("ccccccccccc") with { Title = " песня AAAAAAAAAAA", Artist = "исполнитель" };
        Assert.False(TrackToast.ShouldShow(On, clip, Seen("AAAAAAAAAAA"), false, false));
    }

    [Fact]
    public void Shows_ForAnotherSongOfTheSameArtist() =>
        Assert.True(TrackToast.ShouldShow(On, Song("bbbbbbbbbbb"), Seen("aaaaaaaaaaa") with { Title = "Другая" }, false, false));

    // Первая песня после запуска — та, что программа восстановила: о ней карточки нет.
    [Fact]
    public void Hidden_ForTheFirstSongAfterStart() =>
        Assert.False(TrackToast.ShouldShow(On, Song("aaaaaaaaaaa"), null, false, false));

    [Theory]
    [InlineData(false, false, true, false)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, false, true)]
    public void Hidden_WhenPausedRestoringOrUserBusy(bool playing, bool restoring, bool quiet, bool playerOpen) =>
        Assert.False(TrackToast.ShouldShow(On, Song("bbbbbbbbbbb", playing, restoring), Seen("aaaaaaaaaaa"), playerOpen, quiet));

    [Fact]
    public void Hidden_WhenTurnedOff() =>
        Assert.False(TrackToast.ShouldShow(new AppSettings { TrackToast = false }, Song("bbbbbbbbbbb"), Seen("aaaaaaaaaaa"), false, false));

    [Theory]
    [InlineData(0, 2)]
    [InlineData(6, 6)]
    [InlineData(99, 15)]
    public void Duration_StaysInBounds(int saved, int seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), TrackToast.Duration(new AppSettings { TrackToastSeconds = saved }));
}

// Лава за стеклом окна — как у виджета (12.11.2026): только со стеклом, со стеклом в окне и когда лава под стеклом видна.
public sealed class PageLavaTests
{
    [Fact]
    public void Wanted_WhenWidgetHasLava() => Assert.True(YtmBar.Shell.PageLava.Wanted(new AppSettings { GlassLava = true }));

    [Fact]
    public void NotWanted_ByDefault_GlassHasNoLava() => Assert.False(YtmBar.Shell.PageLava.Wanted(new AppSettings()));

    [Theory]
    [InlineData(false, true, true, 67)]
    [InlineData(true, false, true, 67)]
    [InlineData(true, true, false, 67)]
    [InlineData(true, true, true, 0)]
    public void NotWanted_WithoutGlassOrLava(bool glass, bool page, bool lava, double tint) =>
        Assert.False(YtmBar.Shell.PageLava.Wanted(new AppSettings { GlassWidgets = glass, GlassPage = page, PageLava = lava, GlassTintPercent = tint, GlassLava = true }));
}
