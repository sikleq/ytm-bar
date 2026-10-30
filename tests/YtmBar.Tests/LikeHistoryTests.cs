using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class LikeHistoryTests
{
    private const string Song = "4NRXx6U8ABQ";
    private const string Other = "JGwWNGJdvx8";

    private static PlayerState S(string id, LikeStatus like) => PlayerState.Empty with { VideoId = id, Title = "t", Like = like };

    [Fact]
    public void Undo_RemovesFreshLike_ByPressingLikeAgain()
    {
        var h = new LikeHistory();
        h.Observe(S(Song, LikeStatus.Indifferent));
        h.Observe(S(Song, LikeStatus.Like));

        Assert.Equal(LikeButton.Like, h.Undo(S(Song, LikeStatus.Like)));
    }

    [Fact]
    public void Undo_ReturnsLike_AfterSwitchToDislike()
    {
        var h = new LikeHistory();
        h.Observe(S(Song, LikeStatus.Like));
        h.Observe(S(Song, LikeStatus.Dislike));

        Assert.Equal(LikeButton.Like, h.Undo(S(Song, LikeStatus.Dislike)));
    }

    [Fact]
    public void ChangeMadeByUndo_IsNotRecorded()
    {
        var h = new LikeHistory();
        h.Observe(S(Song, LikeStatus.Indifferent));
        h.Observe(S(Song, LikeStatus.Like));
        h.Undo(S(Song, LikeStatus.Like));

        h.Observe(S(Song, LikeStatus.Indifferent));

        Assert.Equal(0, h.Count);
    }

    [Fact]
    public void Undo_DoesNothing_ForAnotherSong()
    {
        var h = new LikeHistory();
        h.Observe(S(Song, LikeStatus.Indifferent));
        h.Observe(S(Song, LikeStatus.Like));
        h.Observe(S(Other, LikeStatus.Indifferent));

        Assert.Null(h.Undo(S(Other, LikeStatus.Indifferent)));
    }

    [Fact]
    public void SwitchingSongs_IsNotALikeChange()
    {
        var h = new LikeHistory();
        h.Observe(S(Song, LikeStatus.Like));
        h.Observe(S(Other, LikeStatus.Indifferent));
        h.Observe(PlayerState.Empty with { VideoId = Other, Title = "t" }); // мгновенный показ следующей песни: отметка ещё неизвестна

        Assert.Equal(0, h.Count);
    }

    [Fact]
    public void History_KeepsLastTwenty()
    {
        var h = new LikeHistory();
        h.Observe(S(Song, LikeStatus.Indifferent));
        for (var i = 0; i < 30; i++)
            h.Observe(S(Song, i % 2 == 0 ? LikeStatus.Like : LikeStatus.Indifferent));

        Assert.Equal(LikeHistory.Limit, h.Count);
    }
}
