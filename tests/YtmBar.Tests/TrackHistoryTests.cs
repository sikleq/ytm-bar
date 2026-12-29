using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class TrackHistoryTests
{
    private const string Song = "4NRXx6U8ABQ";
    private const string Other = "JGwWNGJdvx8";
    private static readonly DateTime Now = new(2026, 10, 30, 22, 0, 0);

    private static PlayerState S(string id, LikeStatus like, bool playing = true, int position = 30, int duration = 200) =>
        PlayerState.Empty with { VideoId = id, Title = "t " + id, Like = like, Playing = playing, Position = position, Duration = duration };

    private static TrackHistory With(params PlayerState[] states)
    {
        var h = new TrackHistory();
        foreach (var s in states)
            h.Observe(s, Now);
        return h;
    }

    [Fact]
    public void UndoDislike_ReturnsToSong_WhenSiteAlreadySwitched()
    {
        var h = With(S(Song, LikeStatus.Indifferent), S(Song, LikeStatus.Dislike), S(Other, LikeStatus.Indifferent));

        var step = Assert.IsType<SetLikeStep>(h.UndoLatest(S(Other, LikeStatus.Indifferent)));

        Assert.Equal(Song, step.VideoId);
        Assert.Equal(LikeStatus.Indifferent, step.Target);
        Assert.NotNull(step.ReturnToPlaylist);
    }

    [Fact]
    public void Dislike_DoesNotAddSwitch_WhenSiteSkipsTheSong()
    {
        var h = With(S(Song, LikeStatus.Indifferent), S(Song, LikeStatus.Dislike), S(Other, LikeStatus.Indifferent));

        Assert.DoesNotContain(h.Items, a => a.Kind == TrackActionKind.Switched);
    }

    [Fact]
    public void UndoDislike_StaysOnSong_WhenItIsStillPlaying()
    {
        var h = With(S(Song, LikeStatus.Indifferent), S(Song, LikeStatus.Dislike));

        var step = Assert.IsType<SetLikeStep>(h.UndoLatest(S(Song, LikeStatus.Dislike)));

        Assert.Null(step.ReturnToPlaylist);
    }

    // У трека и клипа разные videoId, песня одна (29.12.2026).
    [Fact]
    public void Clip_OfTheSameSong_IsNotASwitch()
    {
        var h = With(S(Song, LikeStatus.Indifferent) with { Title = "Песня" }, S(Other, LikeStatus.Indifferent) with { Title = "Песня" });

        Assert.Empty(h.Items);
    }

    [Fact]
    public void Clip_WithAnotherTitle_IsNotASwitch()
    {
        var h = With(S(Song, LikeStatus.Indifferent) with { PairVideoId = Other }, S(Other, LikeStatus.Indifferent) with { PairVideoId = Song });

        Assert.Empty(h.Items);
    }

    [Fact]
    public void PairAndLateTitle_AreReadFromThePage()
    {
        var state = PlayerState.Parse("{\"type\":\"state\",\"videoId\":\"4NRXx6U8ABQ\",\"pairVideoId\":\"JGwWNGJdvx8\",\"titleLate\":true}");

        Assert.Equal(Other, state?.PairVideoId);
        Assert.True(state?.TitleLate);
    }

    [Fact]
    public void UndoFailed_LetsUndoAgain()
    {
        var h = With(S(Song, LikeStatus.Indifferent), S(Song, LikeStatus.Like), S(Other, LikeStatus.Indifferent, playing: false));
        var id = h.Items.Single(a => a.Kind == TrackActionKind.Like).Id;
        Assert.NotNull(h.Undo(id, S(Other, LikeStatus.Indifferent), Now));

        h.UndoFailed(Other, Now);
        Assert.True(h.Items.Single(a => a.Id == id).Undone);
        h.UndoFailed(Song, Now.AddSeconds(3));

        Assert.False(h.Items.Single(a => a.Id == id).Undone);
        Assert.NotNull(h.Undo(id, S(Other, LikeStatus.Indifferent), Now));
    }

    [Theory]
    [InlineData("{\"type\":\"likeFailed\",\"videoId\":\"4NRXx6U8ABQ\",\"message\":\"сайт ответил 401\"}", "4NRXx6U8ABQ")]
    [InlineData("{\"type\":\"likeFailed\",\"videoId\":\"x\"}", null)]
    [InlineData("{\"type\":\"error\",\"message\":\"x\"}", null)]
    public void LikeFailedMessage_IsParsed(string json, string? videoId) =>
        Assert.Equal(videoId, PageError.TryParseLikeFailed(json)?.VideoId);

    [Fact]
    public void Like_IsRecorded_AndUndoReturnsPreviousMark()
    {
        var h = With(S(Song, LikeStatus.Indifferent), S(Song, LikeStatus.Like));

        var action = Assert.Single(h.Items);
        Assert.Equal(TrackActionKind.Like, action.Kind);
        Assert.Equal(new SetLikeStep(Song, LikeStatus.Indifferent, IsCurrent: true), h.UndoLatest(S(Song, LikeStatus.Like)));
    }

    [Fact]
    public void Undo_WorksForSongThatNoLongerPlays()
    {
        // Случайный дизлайк: сайт сам переключил на следующую песню.
        var h = With(S(Song, LikeStatus.Like), S(Song, LikeStatus.Dislike), S(Other, LikeStatus.Indifferent));
        var dislike = h.Items.Single(a => a.Kind == TrackActionKind.Dislike);

        var step = h.Undo(dislike.Id, S(Other, LikeStatus.Indifferent));

        Assert.Equal(new SetLikeStep(Song, LikeStatus.Like, IsCurrent: false, ReturnToPlaylist: ""), step);
    }

    [Fact]
    public void UnfinishedSong_IsRecordedAsSwitched_AndUndoReplaysIt()
    {
        var h = With(S(Song, LikeStatus.Indifferent, position: 40), S(Other, LikeStatus.Indifferent));

        var action = Assert.Single(h.Items);
        Assert.Equal(TrackActionKind.Switched, action.Kind);
        Assert.Equal(new ReplayStep(Song, ""), h.UndoLatest(S(Other, LikeStatus.Indifferent)));
    }

    [Theory]
    [InlineData(true, 198)]   // дослушана до конца
    [InlineData(false, 40)]   // стояла на паузе, включили другую
    public void FinishedOrPausedSong_IsNotSwitched(bool playing, int position)
    {
        var h = With(S(Song, LikeStatus.Indifferent, playing, position), S(Other, LikeStatus.Indifferent));

        Assert.Empty(h.Items);
    }

    // Запись владельца 02.11.2026: дизлайк, сайт включил следующую песню, на её кнопке ещё 1,5 с виден дизлайк.
    [Fact]
    public void DislikeLeftOnNextSong_IsNotRecorded_AndUndoReturnsDislikedSong()
    {
        var h = With(
            S(Song, LikeStatus.Indifferent),
            S(Song, LikeStatus.Dislike),
            S(Other, LikeStatus.Unknown) with { LikeSettled = false },
            S(Other, LikeStatus.Indifferent));

        var action = Assert.Single(h.Items);
        Assert.Equal(TrackActionKind.Dislike, action.Kind);
        Assert.Equal(Song, action.VideoId);
        var step = Assert.IsType<SetLikeStep>(h.UndoLatest(S(Other, LikeStatus.Indifferent)));
        Assert.Equal(Song, step.VideoId);
        Assert.Equal(LikeStatus.Indifferent, step.Target);
    }

    // После «Нравится» и обычного переключения на следующей песне тоже миг виден чужой лайк.
    [Fact]
    public void MarkLeftOnNextSong_IsNotBaseline()
    {
        var h = With(
            S(Song, LikeStatus.Like, playing: false),
            S(Other, LikeStatus.Like, playing: false) with { LikeSettled = false },
            S(Other, LikeStatus.Indifferent, playing: false));

        Assert.Empty(h.Items);
        Assert.Null(h.UndoLatest(S(Other, LikeStatus.Indifferent)));
    }

    [Fact]
    public void ChangeMadeByUndo_IsNotRecorded()
    {
        var h = With(S(Song, LikeStatus.Indifferent), S(Song, LikeStatus.Like));
        h.UndoLatest(S(Song, LikeStatus.Like));

        h.Observe(S(Song, LikeStatus.Indifferent), Now);

        Assert.True(Assert.Single(h.Items).Undone);
    }

    [Fact]
    public void ManualChange_IsRecorded_WhenUndoNeverReachedThePage()
    {
        var h = With(S(Song, LikeStatus.Indifferent), S(Song, LikeStatus.Like));
        h.Undo(h.Items[0].Id, S(Song, LikeStatus.Like), Now);

        // Кнопка сайта так и не обновилась, через 10 с владелец сам снял отметку.
        h.Observe(S(Song, LikeStatus.Indifferent), Now.AddSeconds(10));

        Assert.Equal(TrackActionKind.RemoveLike, h.Items[0].Kind);
    }

    [Fact]
    public void UndoLatest_SkipsAlreadyUndone()
    {
        var h = With(S(Song, LikeStatus.Indifferent), S(Song, LikeStatus.Like), S(Song, LikeStatus.Dislike));
        h.UndoLatest(S(Song, LikeStatus.Dislike));

        var step = h.UndoLatest(S(Song, LikeStatus.Dislike));

        Assert.Equal(new SetLikeStep(Song, LikeStatus.Indifferent, IsCurrent: true), step);
        Assert.Null(h.UndoLatest(S(Song, LikeStatus.Dislike)));
    }

    [Fact]
    public void FirstKnownMark_AndUnknownMark_AreNotChanges()
    {
        // Мгновенный показ следующей песни: отметка ещё неизвестна, потом приходит настоящая.
        var h = With(S(Song, LikeStatus.Like, playing: false), PlayerState.Empty with { VideoId = Other, Title = "t" },
            S(Other, LikeStatus.Dislike, playing: false));

        Assert.Empty(h.Items);
    }

    [Fact]
    public void History_KeepsLastHundred_NewestFirst()
    {
        var h = new TrackHistory();
        h.Observe(S(Song, LikeStatus.Indifferent), Now);
        for (var i = 0; i < 130; i++)
            h.Observe(S(Song, i % 2 == 0 ? LikeStatus.Like : LikeStatus.Indifferent), Now.AddSeconds(i));

        Assert.Equal(TrackHistory.Limit, h.Items.Count);
        Assert.True(h.Items[0].At > h.Items[^1].At);
    }

    [Theory]
    [InlineData(LikeStatus.Like, LikeStatus.Indifferent, LikeButton.Like)]
    [InlineData(LikeStatus.Indifferent, LikeStatus.Like, LikeButton.Like)]
    [InlineData(LikeStatus.Indifferent, LikeStatus.Dislike, LikeButton.Dislike)]
    [InlineData(LikeStatus.Like, LikeStatus.Dislike, LikeButton.Like)]
    public void ButtonFor_PressesTheRightToggle(LikeStatus target, LikeStatus current, LikeButton expected)
    {
        Assert.Equal(expected, TrackHistory.ButtonFor(target, current));
    }
}
