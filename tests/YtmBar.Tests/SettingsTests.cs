using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ytmbar-tests-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Load_ReturnsDefaults_WhenFileMissing()
    {
        var s = new SettingsStore(FilePath).Load();

        Assert.False(s.ShowVideo);
        Assert.True(s.StartWithWindows);
        Assert.Equal(BarsPlacement.NearTray, s.BarsPlacement);
        Assert.Null(s.LastSession);
    }

    [Fact]
    public void SaveThenLoad_KeepsEverything()
    {
        var store = new SettingsStore(FilePath);
        var saved = new AppSettings
        {
            ShowVideo = true,
            StartWithWindows = false,
            BarsPalette = BarsPalette.Accent,
            BarsMode = BarsMode.Wave,
            BarsPlacement = BarsPlacement.NextToWidget,
            BarsCollapsed = true,
            BarsWidth = BarsWidth.Wide,
            BarsCustomColors = "00FF00,0000FF,FF0000",
            BarsReactToSound = false,
            ShowVolumeBlock = false,
            MiniLeft = 10,
            MiniTop = 20,
            MiniWidth = 480,
            MiniHeight = 270,
            FlyoutLeft = 30,
            FlyoutTop = 40,
            FlyoutPinned = true,
            LastSession = new LastSession("4NRXx6U8ABQ", "RDAMVM4NRXx6U8ABQ", 42),
        };

        store.Save(saved);

        Assert.Equal(saved, store.Load());
    }

    [Theory]
    [InlineData(BarsMode.Mirror)]
    [InlineData(BarsMode.Led)]
    [InlineData(BarsMode.Pixel)]
    [InlineData(BarsMode.Scope)]
    public void SaveThenLoad_KeepsNewBarsModes(BarsMode mode)
    {
        var store = new SettingsStore(FilePath);

        store.Save(new AppSettings { BarsMode = mode });

        Assert.Equal(mode, store.Load().BarsMode);
    }

    [Fact]
    public void Load_ReturnsDefaults_WhenFileIsBroken()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ not json");

        Assert.Equal(new AppSettings(), new SettingsStore(FilePath).Load());
    }

    [Fact]
    public void Load_DropsSessionWithUnsafeIds()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, """{"LastSession":{"VideoId":"x'); alert(1)//","PlaylistId":"","Position":5}}""");

        Assert.Null(new SettingsStore(FilePath).Load().LastSession);
    }
}

public sealed class SessionTrackerTests
{
    private static PlayerState Playing(string id, int position, string playlist = "") =>
        PlayerState.Empty with { VideoId = id, Title = "t", Position = position, PlaylistId = playlist };

    [Fact]
    public void Next_SavesAtOnce_WhenTrackChanges()
    {
        var tracker = new SessionTracker(null, DateTime.MinValue);
        var now = new DateTime(2026, 10, 30, 12, 0, 0);

        Assert.NotNull(tracker.Next(Playing("4NRXx6U8ABQ", 3), now));
        Assert.Equal("JGwWNGJdvx8", tracker.Next(Playing("JGwWNGJdvx8", 0), now.AddSeconds(1))!.VideoId);
    }

    [Fact]
    public void Next_SavesPosition_OnlyEvery15Seconds()
    {
        var tracker = new SessionTracker(null, DateTime.MinValue);
        var now = new DateTime(2026, 10, 30, 12, 0, 0);
        tracker.Next(Playing("4NRXx6U8ABQ", 0), now);

        Assert.Null(tracker.Next(Playing("4NRXx6U8ABQ", 5), now.AddSeconds(5)));
        Assert.Equal(16, tracker.Next(Playing("4NRXx6U8ABQ", 16), now.AddSeconds(16))!.Position);
    }

    [Fact]
    public void Next_KeepsRestoredPosition_WhilePageStartsTrackFromZero()
    {
        var started = new DateTime(2026, 10, 31, 9, 0, 0);
        var tracker = new SessionTracker(new LastSession("4NRXx6U8ABQ", "", 120), started);

        Assert.Null(tracker.Next(Playing("4NRXx6U8ABQ", 0), started.AddSeconds(2)));
    }

    [Fact]
    public void Next_IgnoresStateWithoutTrack() =>
        Assert.Null(new SessionTracker(null, DateTime.MinValue).Next(PlayerState.Empty, DateTime.Now));
}

public sealed class PopupPlacementTests
{
    private static readonly PixelRect Screen = new(0, 0, 1920, 1040);

    [Fact]
    public void Above_CentersOverWidget() =>
        Assert.Equal(new PixelRect(424, 544, 420, 480),
            MiniPlacement.Above(new PixelRect(474, 1032, 320, 48), Screen, 420, 480, 8));

    [Fact]
    public void Above_StaysInsideWorkArea() =>
        Assert.Equal(0, MiniPlacement.Above(new PixelRect(10, 1032, 100, 48), Screen, 420, 480, 8).Left);
}

public sealed class MiniOnTopSettingTests
{
    [Fact]
    public void HistoryPinned_IsOffByDefault() => Assert.False(new AppSettings().HistoryPinned);

    [Fact]
    public void MiniOnTop_IsOnByDefault() => Assert.True(new AppSettings().MiniOnTop);

    [Fact]
    public void MiniOnTop_StaysOn_WhenSettingsFileIsFromOlderVersion()
    {
        var file = Path.Combine(Path.GetTempPath(), "ytmbar-ontop-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(file, """{"ShowVideo":false}""");
            Assert.True(new SettingsStore(file).Load().MiniOnTop);
        }
        finally
        {
            File.Delete(file);
        }
    }
}

public sealed class PageCommandTests
{
    [Theory]
    [InlineData("exitMini", PageCommand.ExitMini)]
    [InlineData("toggleMini", PageCommand.ToggleMini)]
    [InlineData("resetMini", PageCommand.ResetMini)]
    [InlineData("toggleFlyout", PageCommand.ToggleFlyout)]
    [InlineData("showHistory", PageCommand.ShowHistory)]
    [InlineData("showSettings", PageCommand.ShowSettings)]
    [InlineData("toggleMiniOnTop", PageCommand.ToggleMiniOnTop)]
    [InlineData("undo", PageCommand.Undo)]
    [InlineData("toggleVolume", PageCommand.ToggleVolume)]
    public void TryParse_KnowsAppCommands(string name, PageCommand expected) =>
        Assert.Equal(expected, PageCommands.TryParse($$"""{"type":"command","name":"{{name}}"}"""));

    [Theory]
    [InlineData("""{"type":"command","name":"formatDisk"}""")]
    [InlineData("""{"type":"state","name":"exitMini"}""")]
    [InlineData("nope")]
    public void TryParse_RejectsEverythingElse(string json) =>
        Assert.Null(PageCommands.TryParse(json));
}
