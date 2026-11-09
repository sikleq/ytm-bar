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
            BarsColorProfiles = "00FF00;0000FF,FF0000",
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
    [InlineData("Sunset", "Bars", BarsPalette.Cover, BarsMode.Bars)]
    [InlineData("YouTubeRed", "Dots", BarsPalette.Cover, BarsMode.Led)]
    [InlineData("Accent", "Dots", BarsPalette.Accent, BarsMode.Led)]
    [InlineData("Accent", "Pixel", BarsPalette.Accent, BarsMode.Led)]
    [InlineData("Accent", "Mirror", BarsPalette.Accent, BarsMode.Bars)]
    public void Load_KeepsOtherSettings_WhenRemovedVariantIsSaved(string palette, string mode, BarsPalette expectedPalette, BarsMode expectedMode)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, "{ \"ShowVolumeBlock\": false, \"BarsPalette\": \"" + palette + "\", \"BarsMode\": \"" + mode + "\", \"BarsReactToSound\": false }");

        var loaded = new SettingsStore(FilePath).Load();

        Assert.False(loaded.ShowVolumeBlock);
        Assert.Equal(expectedPalette, loaded.BarsPalette);
        Assert.Equal(expectedMode, loaded.BarsMode);
    }

    [Theory]
    [InlineData(BarsMode.Led)]
    [InlineData(BarsMode.Scope)]
    [InlineData(BarsMode.Glow)]
    [InlineData(BarsMode.Sparks)]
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

    // 03.11.2026: сайт сам открыл прошлую песню, и она сразу затёрла сохранённую, хотя восстановление ещё шло.
    [Fact]
    public void Next_KeepsSavedTrack_WhileSiteShowsItsOwnSongDuringRestore()
    {
        var started = new DateTime(2026, 11, 4, 9, 0, 0);
        var tracker = new SessionTracker(new LastSession("4NRXx6U8ABQ", "", 47), started);

        Assert.Null(tracker.Next(Playing("JGwWNGJdvx8", 0) with { Restoring = true }, started.AddSeconds(3)));
    }

    [Fact]
    public void Next_SavesAgain_WhenRestoreIsOver()
    {
        var started = new DateTime(2026, 11, 4, 9, 0, 0);
        var tracker = new SessionTracker(new LastSession("4NRXx6U8ABQ", "", 47), started);
        tracker.Next(Playing("JGwWNGJdvx8", 0) with { Restoring = true }, started.AddSeconds(3));

        Assert.Equal("JGwWNGJdvx8", tracker.Next(Playing("JGwWNGJdvx8", 0), started.AddSeconds(31))!.VideoId);
    }

    [Fact]
    public void Parse_ReadsRestoringFlag()
    {
        Assert.True(PlayerState.Parse("""{"type":"state","restoring":true}""")!.Restoring);
        Assert.False(PlayerState.Parse("""{"type":"state"}""")!.Restoring);
    }

    [Fact]
    public void Next_IgnoresStateWithoutTrack() =>
        Assert.Null(new SessionTracker(null, DateTime.MinValue).Next(PlayerState.Empty, DateTime.Now));
}

public sealed class SettingsSectionsTests
{
    private static YtmBar.Shell.SettingsMenu Menu(AppSettings settings)
    {
        var file = Path.Combine(Path.GetTempPath(), "ytmbar-sections-" + Guid.NewGuid().ToString("N") + ".json");
        var store = new SettingsStore(file);
        store.Save(settings);
        return new YtmBar.Shell.SettingsMenu(new SettingsService(store), () => { }, () => { }, () => { }, () => { }, () => { }, () => { }, _ => null, YtmBar.Shell.EditorScene.Empty);
    }

    private static IEnumerable<YtmBar.Shell.SettingsEntry> Flat(IEnumerable<YtmBar.Shell.SettingsEntry> entries) =>
        entries.SelectMany(e => new[] { e }.Concat(Flat(e.Children ?? [])));

    [Fact]
    public void Sections_CoverBothThemesAndBars()
    {
        var glass = Titles(new AppSettings { GlassWidgets = true });
        var standard = Titles(new AppSettings { GlassWidgets = false });

        Assert.Contains("Толщина стекла", glass);
        Assert.DoesNotContain("Заметность блока", glass);
        Assert.Contains("Заметность блока", standard);
        Assert.DoesNotContain("Толщина стекла", standard);
        Assert.Contains("Запускать вместе с Windows", glass);
        // Каждая настройка во вкладке ровно в одном месте: стиль — плитками, «Уменьшить» — кнопкой на рисунке визуализатора.
        Assert.Single(glass, t => t == "Стекло в окне программы");
        Assert.DoesNotContain("Стиль", glass);
        Assert.DoesNotContain("Уменьшить", glass);
    }

    // Размеры визуализатора в одной группе (просьба владельца 09.11.2026).
    [Fact]
    public void Visualizer_SizesAreTogether()
    {
        var look = Menu(new AppSettings()).Sections().Single(s => s.Title == YtmBar.Shell.SettingsMenu.LookSectionTitle);
        var bars = look.Parts!.Single(p => p.Title == "Визуализатор");
        var size = bars.Entries.Single(e => e.Text == "Размер");

        Assert.Equal(["Ширина блока", "Толщина полос"], size.Children!.Select(c => c.Text));
    }

    private static List<string> Titles(AppSettings settings) =>
        Menu(settings).Sections().SelectMany(s => Flat(s.AllEntries)).Select(e => e.Text).ToList();

    // Владелец просил всю настройку вида одним разделом (09.11.2026): четыре места частями, отдельных разделов у них нет.
    [Fact]
    public void Sections_LookIsOneSectionWithFourParts()
    {
        var sections = Menu(new AppSettings()).Sections();
        var look = Assert.Single(sections, s => s.Title == YtmBar.Shell.SettingsMenu.LookSectionTitle);

        Assert.Equal(["Виджет", "Всплывающий плеер", "Окно программы", "Визуализатор"], look.Parts!.Select(p => p.Title));
        Assert.All(look.Parts!, p => Assert.NotNull(p.Editor));
        Assert.DoesNotContain(sections, s => look.Parts!.Any(p => p.Title == s.Title));
        // Плеер настраивается только рисунком; у виджета под рисунком тема блоков, у окна — его стекло (просьба 09.11.2026).
        Assert.Empty(look.Parts![1].Entries);
        Assert.Equal(YtmBar.Shell.SettingsMenu.ThemeChoiceTitle, look.Parts![0].Entries[0].Text);
        Assert.Equal(["Стекло в окне программы"], look.Parts![2].Entries.Select(e => e.Text));
        Assert.DoesNotContain(sections, s => s.Title == "Оформление");
    }

    // Раздел «Воспроизведение» был почти пустым (09.11.2026): в нём горячие клавиши, у каждого действия своё сочетание.
    [Fact]
    public void Playback_HasHotkeyForEveryAction()
    {
        var playback = Menu(new AppSettings()).Sections().Single(s => s.Title == "Воспроизведение");
        var hotkeys = playback.Entries.Single(e => e.Text == YtmBar.Shell.SettingsMenu.HotkeysTitle).Children!.Where(e => e.IsHotkey).ToList();

        Assert.Equal(HotkeyMap.Actions.Select(a => a.Text), hotkeys.Select(e => e.Text));
        Assert.Equal("Ctrl+Alt+Space", hotkeys[0].Value);
    }

    [Fact]
    public void WindowGlass_IsHiddenWithStandardTheme()
    {
        var look = Menu(new AppSettings { GlassWidgets = false }).Sections().Single(s => s.Title == YtmBar.Shell.SettingsMenu.LookSectionTitle);

        Assert.Empty(look.Parts![2].Entries);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void VolumeBlockPiece_HidesAndShowsTheBlock(bool shown)
    {
        var before = new AppSettings { ShowVolumeBlock = !shown };
        var piece = YtmBar.Shell.LayoutPiece.VolumeBlock(before);

        var after = piece.Set(before, shown);

        Assert.Equal(!shown, piece.Shown);
        Assert.Equal(shown, after.ShowVolumeBlock);
    }

    [Fact]
    public void Choice_MarksCurrentOption()
    {
        var look = Menu(new AppSettings { GlassWidgets = false }).Sections().Single(s => s.Title == YtmBar.Shell.SettingsMenu.LookSectionTitle);
        var themes = look.Parts![0].Entries[0];

        Assert.True(themes.Choice);
        Assert.Equal([false, true], themes.Children!.Select(c => c.Checked == true));
    }
}

public sealed class BlockThemeTests
{
    // Кисти в ресурсах окна замораживаются; смена вида не должна падать ни в игре, ни на паузе (падало 01.11.2026).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BlockLook_SurvivesResourcesAndReplacement(bool playing)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var theme = BlockTheme.From(new AppSettings());
                var resources = new System.Windows.ResourceDictionary();
                var first = YtmBar.Shell.BlockLook.Create(theme, [new Rgb(255, 0, 0)], System.Windows.Media.Colors.White, playing);
                resources["Block"] = first.Block;
                resources["BlockHover"] = first.BlockHover;
                first.StopMotion();
                var second = YtmBar.Shell.BlockLook.Create(theme, [], System.Windows.Media.Colors.White, !playing);
                resources["Block"] = second.Block;
                second.StopMotion();
                // Цвет новой песни перетекает из прежнего и на паузе: кисть в ресурсах не должна мешать анимации.
                var third = YtmBar.Shell.BlockLook.Create(theme, [new Rgb(255, 0, 0)], System.Windows.Media.Colors.White, playing, first);
                var fourth = YtmBar.Shell.BlockLook.Create(theme, [new Rgb(0, 0, 255)], System.Windows.Media.Colors.White, playing, third);
                resources["Block"] = fourth.Block;
                resources["BlockHover"] = fourth.BlockHover;
                fourth.StopMotion();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }

    [Fact]
    public void Standard_ByDefault_LooksLikeThePlainBlock()
    {
        var theme = BlockTheme.From(new AppSettings { GlassWidgets = false });

        Assert.Equal(0x12, theme.FillAlpha);
        Assert.Equal(6, theme.Radius);
        Assert.Null(theme.TintAlpha);
        Assert.False(theme.Sheen);
        Assert.False(theme.Edge);
    }

    [Fact]
    public void Glass_ByDefault_HasTintSheenAndEdge()
    {
        var theme = BlockTheme.From(new AppSettings());

        Assert.True(theme.Glass);
        Assert.NotNull(theme.TintAlpha);
        Assert.True(theme.Sheen && theme.Edge);
    }

    [Fact]
    public void Themes_KeepTheirOwnSettings()
    {
        var settings = new AppSettings { GlassCorners = CornerStyle.Capsule, StandardTint = TintLevel.Strong };

        Assert.Equal(20, BlockTheme.From(settings).Radius);
        Assert.Equal(TintLevel.Strong, BlockTheme.From(settings with { GlassWidgets = false }).Tint);
    }

    // 09.11.2026: «плотное» стекло было просто мутнее. Толщина: середина почти прозрачна, растёт свет у краёв.
    [Fact]
    public void GlassThickness_KeepsCenterClear_AndAddsLightAtTheEdges()
    {
        var bodies = Enum.GetValues<FillLevel>()
            .Select(f => BlockTheme.From(new AppSettings { GlassFill = f }))
            .ToList();

        Assert.All(bodies, t => Assert.True(t.FillAlpha <= 0x08));
        Assert.True(bodies.Zip(bodies.Skip(1)).All(p =>
            p.First.GlassBody.Rim < p.Second.GlassBody.Rim
            && p.First.GlassBody.Band < p.Second.GlassBody.Band
            && p.First.GlassBody.Light < p.Second.GlassBody.Light));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Fill_NeverFullyTransparent_SoMouseStillHitsTheBlock(bool glass)
    {
        foreach (var fill in Enum.GetValues<FillLevel>())
            Assert.True(BlockTheme.From(new AppSettings { GlassWidgets = glass, GlassFill = fill, StandardFill = fill }).FillAlpha > 0);
    }

    [Theory]
    [InlineData("glass", true)]
    [InlineData(" Standard\r\n", false)]
    [InlineData("что-то", null)]
    public void InstallTheme_ReadsInstallerAnswer(string text, bool? expected) =>
        Assert.Equal(expected, InstallTheme.ParseGlass(text));
}

public sealed class GlassTests
{
    private static readonly Rgb Red = new(255, 0, 0);
    private static readonly Rgb Blue = new(0, 0, 255);

    [Fact]
    public void GlassWidgets_IsOnByDefault() => Assert.True(new AppSettings().GlassWidgets);

    [Fact]
    public void GlassWidgets_CanBeTurnedOffAndStaysOff()
    {
        var file = Path.Combine(Path.GetTempPath(), "ytmbar-glass-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var store = new SettingsStore(file);
            store.Save(new AppSettings { GlassWidgets = false });
            Assert.False(store.Load().GlassWidgets);
        }
        finally
        {
            File.Delete(file);
        }
    }

    // Вид создаётся заново на паузе и на новой песне: пятно должно продолжать с той же точки и без рывка на границе круга.
    [Fact]
    public void Lava_MovesWithoutJumps()
    {
        foreach (var path in LavaLamp.Paths)
        {
            var step = TimeSpan.FromSeconds(0.05);
            var previous = path.At(TimeSpan.Zero);
            for (var t = step; t < path.Period * 2; t += step)
            {
                var now = path.At(t);
                Assert.True(Math.Abs(now.X - previous.X) < 0.02 && Math.Abs(now.Y - previous.Y) < 0.02, $"рывок на {t}");
                previous = now;
            }
            Assert.Equal(path.Points[0].X, path.At(path.Period).X, precision: 6);
            Assert.Equal(path.Points[1].Y, path.At(path.Period / path.Points.Count).Y, precision: 6);
        }
    }

    [Fact]
    public void Lava_RepeatsCoverColors_WhenThereAreFewerThanBlobs() =>
        Assert.Equal([Red, Blue, Red], LavaLamp.Colors([Red, Blue]));

    [Fact]
    public void Lava_HasNoBlobs_WithoutCover() => Assert.Empty(LavaLamp.Colors([]));

    [Fact]
    public void Marquee_StandsStill_WhenTextFits()
    {
        Assert.Null(Marquee.For(100, 200));
        Assert.Null(Marquee.For(200.4, 200));
    }

    [Fact]
    public void Marquee_LoopEndsExactlyWhereItStarts_WhenTextIsLonger()
    {
        var plan = Marquee.For(300.3, 200);

        Assert.NotNull(plan);
        Assert.Equal(301 + Marquee.Gap, plan.Distance);
        Assert.True(plan.Total > plan.Hold);
    }

    // Бегущая строка создаёт анимации во время раскладки и останавливает их: падение здесь вылезло бы окном ошибки на панели.
    [Fact]
    public void MarqueeText_SurvivesLayoutPauseAndNewText()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var text = new YtmBar.Shell.MarqueeText { Text = new string('W', 200), Running = true };
                var size = new System.Windows.Size(100, 20);
                text.Measure(size);
                text.Arrange(new System.Windows.Rect(size));
                Assert.NotNull(text.OpacityMask);
                text.Running = false;
                text.Running = true;
                text.Text = "коротко";
                text.Measure(size);
                text.Arrange(new System.Windows.Rect(size));
                Assert.Null(text.OpacityMask);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }

    // Было: на всё время мини-клипа оттенок замирал, и при переключении песен не менялся (01.11.2026).
    [Fact]
    public void Tint_FollowsNewCover_EvenInMiniScreen() =>
        Assert.Equal([Blue], CoverTint.Next([Red], [Blue], monochrome: false, mini: true));

    [Fact]
    public void Tint_IsNotLost_WhileCoverLoads() => Assert.Equal([Red], CoverTint.Next([Red], [], monochrome: false, mini: false));

    // Было: чёрно-белая обложка брала цвет прошлой песни.
    [Fact]
    public void Tint_IsSilver_ForMonochromeCover() =>
        Assert.Equal(CoverTint.Silver, CoverTint.Next([Red], [Blue], monochrome: true, mini: false));

    [Fact]
    public void Tint_StaysColored_WhenMiniScreenVideoIsMonochrome() =>
        Assert.Equal([Red], CoverTint.Next([Red], [], monochrome: true, mini: true));

    [Fact]
    public void Tint_IsSilver_WhenMiniScreenStartsOnMonochromeCover() =>
        Assert.Equal(CoverTint.Silver, CoverTint.Next([], [], monochrome: true, mini: true));

    private static byte[] Pixels(int gray, int colored)
    {
        var bytes = new List<byte>();
        for (var i = 0; i < gray; i++)
            bytes.AddRange(new byte[] { 120, 120, 120, 255 });
        for (var i = 0; i < colored; i++)
            bytes.AddRange(new byte[] { 0, 60, 230, 255 });
        return [.. bytes];
    }

    [Theory]
    [InlineData(100, 0, true)]
    [InlineData(97, 3, true)]   // чёрно-белое фото с цветной надписью
    [InlineData(70, 30, false)]
    [InlineData(0, 100, false)]
    public void Cover_IsMonochrome_WhenFewPixelsAreColored(int gray, int colored, bool expected) =>
        Assert.Equal(expected, CoverColors.IsMonochrome(Pixels(gray, colored)));

    [Fact]
    public void Tint_IsEmpty_WithoutCover() => Assert.Null(CoverTint.Ends([]));

    [Fact]
    public void Tint_UsesOneColorOnBothEnds_WhenCoverHasOne() => Assert.Equal((Red, Red), CoverTint.Ends([Red]));

    [Fact]
    public void Tint_GoesFromFirstColorToSecond() => Assert.Equal((Red, Blue), CoverTint.Ends([Red, Blue, Red]));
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
    [InlineData("reactLike", PageCommand.ReactLike)]
    [InlineData("reactDislike", PageCommand.ReactDislike)]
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
