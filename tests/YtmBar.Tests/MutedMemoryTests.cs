using YtmBar.Core;

namespace YtmBar.Tests;

// Выключенный звук переживает выход из программы (11.11.2026: после перезапуска звук включался сам).
public sealed class MutedMemoryTests
{
    private static readonly PlayerState Song = PlayerState.Empty with { VideoId = "4NRXx6U8ABQ", Title = "Песня" };

    [Fact]
    public void Remembers_WhenUserMutes() =>
        Assert.True(AppSettings.ShouldRememberMuted(Song with { Muted = true }, saved: false, restoreAsked: true));

    [Fact]
    public void Remembers_WhenUserUnmutes() =>
        Assert.True(AppSettings.ShouldRememberMuted(Song with { Muted = false }, saved: true, restoreAsked: true));

    // На время восстановления звук выключает сама программа: это не выбор человека.
    [Fact]
    public void Ignores_MuteDuringRestore() =>
        Assert.False(AppSettings.ShouldRememberMuted(Song with { Muted = true, Restoring = true }, saved: false, restoreAsked: true));

    // До восстановления сайт показывает своё состояние, а не то, что было при выходе.
    [Fact]
    public void Ignores_StateBeforeRestore() =>
        Assert.False(AppSettings.ShouldRememberMuted(Song with { Muted = false }, saved: true, restoreAsked: false));

    [Fact]
    public void Ignores_PageWithoutSong() =>
        Assert.False(AppSettings.ShouldRememberMuted(PlayerState.Empty with { Muted = false }, saved: true, restoreAsked: true));

    [Fact]
    public void Ignores_NoChange() =>
        Assert.False(AppSettings.ShouldRememberMuted(Song with { Muted = true }, saved: true, restoreAsked: true));
}
