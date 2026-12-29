using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = TestFiles.Dir("store");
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

    // Настройки, которые не прочитались, не пропадают: следующее сохранение затирало их насовсем (29.12.2026).
    [Fact]
    public void Load_KeepsUnreadableFileAside()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ \"BarsMode\": \"FromTheFuture\" }");
        var store = new SettingsStore(FilePath);

        store.Save(store.Load() with { ShowVideo = true });

        Assert.Contains("FromTheFuture", File.ReadAllText(SettingsStore.BadCopy(FilePath)));
        Assert.True(store.Load().ShowVideo);
    }

    // Файл на миг держит другая программа: ждём, а не сбрасываем настройки.
    [Fact]
    public async Task Load_WaitsForFileHeldByAnotherProgram()
    {
        var store = new SettingsStore(FilePath);
        store.Save(new AppSettings { ShowVideo = true });
        var held = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.None);
        var release = Task.Run(async () =>
        {
            await Task.Delay(200);
            held.Dispose();
        });

        var loaded = store.Load();

        await release;
        Assert.True(loaded.ShowVideo);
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
        var file = TestFiles.File("sections");
        var store = new SettingsStore(file);
        store.Save(settings);
        return new YtmBar.Shell.SettingsMenu(new SettingsService(store), () => { }, () => { }, () => { }, () => { }, () => { }, () => { }, _ => null, YtmBar.Shell.EditorScene.Empty);
    }

    private static IEnumerable<YtmBar.Shell.SettingsEntry> Flat(IEnumerable<YtmBar.Shell.SettingsEntry> entries) =>
        entries.SelectMany(e => new[] { e }.Concat(Flat(e.Children ?? [])));

    private static YtmBar.Shell.SettingsSection Part(AppSettings settings, string title) =>
        Menu(settings).Sections().Single(s => s.Title == YtmBar.Shell.SettingsMenu.LookSectionTitle).Parts!.Single(p => p.Title == title);

    // Лава — дополнение к любой теме своим выключателем (12.11.2026): выключена — в карточке только он, включена — все пункты.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Widget_LavaCard_HasItsOwnSwitch(bool glass)
    {
        var off = Part(new AppSettings { GlassWidgets = glass }, "Виджет").Entries.Single(e => e.Text == YtmBar.Shell.SettingsMenu.LavaTitle);
        var on = Part(new AppSettings { GlassWidgets = glass, GlassLava = true, StandardLava = true }, "Виджет").Entries.Single(e => e.Text == YtmBar.Shell.SettingsMenu.LavaTitle);

        Assert.Single(off.Children!);
        Assert.False(off.Children![0].Checked);
        Assert.True(on.Children![0].Checked);
        Assert.Contains(on.Children!, e => e.Text == YtmBar.Shell.SettingsMenu.LavaColorsTitle);
        Assert.Contains(on.Children!, e => e.Slider is not null);
    }

    [Fact]
    public void LavaColors_AreSwatches_WithCurrentChecked()
    {
        var lava = Part(new AppSettings { LavaPalette = LavaPalette.Purple, GlassLava = true }, "Виджет").Entries.Single(e => e.Text == YtmBar.Shell.SettingsMenu.LavaTitle);
        var colors = lava.Children!.Single(e => e.Text == YtmBar.Shell.SettingsMenu.LavaColorsTitle);

        Assert.All(colors.Children!, o => Assert.NotNull(o.Swatch));
        Assert.Equal("Фиолетовый", colors.Children!.Single(o => o.Checked == true).Text);
    }

    // Кружок «Под цвет обложки» — в цветах песни, что играет: в постоянных цветах владелец его не узнал (11.11.2026).
    [Fact]
    public void LavaCoverSwatch_ShowsTheCurrentCover()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                Rgb blue = new(10, 20, 200), orange = new(250, 140, 20), pink = new(250, 80, 150);
                var look = YtmBar.Shell.BlockLook.Create(BlockTheme.From(new AppSettings()), [blue, orange, pink], System.Windows.Media.Colors.White);
                var file = TestFiles.File("cover");
                var store = new SettingsStore(file);
                store.Save(new AppSettings { GlassLava = true });
                var scene = new YtmBar.Shell.EditorScene(() => PlayerState.Empty, () => look, () => true);
                var menu = new YtmBar.Shell.SettingsMenu(new SettingsService(store), () => { }, () => { }, () => { }, () => { }, () => { }, () => { }, _ => null, scene);
                var lava = menu.Sections().Single(s => s.Title == YtmBar.Shell.SettingsMenu.LookSectionTitle).Parts!.Single(p => p.Title == "Виджет")
                    .Entries.Single(e => e.Text == YtmBar.Shell.SettingsMenu.LavaTitle);
                var cover = lava.Children!.Single(e => e.Text == YtmBar.Shell.SettingsMenu.LavaColorsTitle).Children![0];

                var expected = LavaPalettes.FromCover([blue, orange, pink]);
                Assert.Equal([expected.Wax, expected.Liquid, expected.Background], cover.Swatch!);
                Assert.Equal("Под цвет обложки", cover.Text);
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

    // Свои цвета: шарики, вода и фон — по своему выбору цвета; у готовых ламп их нет.
    [Fact]
    public void LavaCustom_ShowsThreeColorPickers()
    {
        static IEnumerable<string> Pickers(LavaPalette palette) =>
            Part(new AppSettings { LavaPalette = palette, GlassLava = true }, "Виджет").Entries.Single(e => e.Text == YtmBar.Shell.SettingsMenu.LavaTitle)
                .Children!.Where(e => e.PickColor is not null).Select(e => e.Text);

        Assert.Equal(["Шарики", "Вода", "Фон"], Pickers(LavaPalette.Custom));
        Assert.Empty(Pickers(LavaPalette.Classic));
    }

    // У визуализатора «Лава» вместо цвета полос и звука — лава; движение и «насколько видна» — только у стекла.
    [Fact]
    public void LavaVisualizer_ShowsLavaInsteadOfBarColors()
    {
        var lava = Part(new AppSettings { BarsMode = BarsMode.Lava }, "Визуализатор");
        var bars = Part(new AppSettings { BarsMode = BarsMode.Bars }, "Визуализатор");

        var card = lava.Entries.Single(e => e.Text == YtmBar.Shell.SettingsMenu.LavaTitle);
        Assert.DoesNotContain(card.Children!, e => e.Checked is not null);
        Assert.DoesNotContain(lava.Entries, e => e.Text == "Звук и эффекты");
        Assert.DoesNotContain(bars.Entries, e => e.Text == YtmBar.Shell.SettingsMenu.LavaTitle);
        Assert.Contains(YtmBar.Shell.SettingsMenu.BarsStyles, s => s.Mode == BarsMode.Lava);
    }

    // Низ меню виджета и трея один (макеты 29.12.2026); автозапуск — только во вкладке настроек.
    [Fact]
    public void WidgetAndTrayMenus_EndWithTheSameItems()
    {
        var store = new SettingsStore(TestFiles.File("menus"));
        store.Save(new AppSettings());
        var menu = new YtmBar.Shell.SettingsMenu(new SettingsService(store), () => { }, () => { }, () => { }, () => { }, () => { }, () => { }, _ => null, YtmBar.Shell.EditorScene.Empty,
            new YtmBar.Shell.SleepControl(new SleepTimer(), () => "a"));
        string[] bottom = ["Таймер сна", "История действий", "Настройки", "Открыть YTM Bar", "Выход"];

        var widget = menu.WidgetEntries().Select(e => e.Text).ToList();
        var tray = menu.TrayEntries([new YtmBar.Shell.TrayItem("Песня", Enabled: false, Note: "Исполнитель")]).ToList();

        Assert.Equal(["Визуализатор", "Оформление", "Блок громкости на панели", "Включать клип, а не трек", "-", .. bottom], widget);
        Assert.Equal(["Песня", "-", .. bottom], tray.Select(e => e.Text));
        Assert.Equal("Исполнитель", tray[0].Note);
    }

    // ПКМ по значку в трее: «Настройки» — сразу вкладка, а не выпадающий список.
    [Fact]
    public void TrayMenu_SettingsOpensTheTab()
    {
        var opened = 0;
        var file = TestFiles.File("tray");
        var store = new SettingsStore(file);
        store.Save(new AppSettings());
        var menu = new YtmBar.Shell.SettingsMenu(new SettingsService(store), () => { }, () => { }, () => { }, () => { }, () => opened++, () => { }, _ => null, YtmBar.Shell.EditorScene.Empty);

        var settings = menu.TrayEntries([new YtmBar.Shell.TrayItem("Играть")]).Single(e => e.Text == YtmBar.Shell.SettingsMenu.TraySettingsTitle);
        settings.Click!();

        Assert.Null(settings.Children);
        Assert.Equal(1, opened);
    }

    [Theory]
    [InlineData(1, "×1")]
    [InlineData(0.5, "×0,5")]
    [InlineData(2.25, "×2,25")]
    public void LavaSpeed_ReadsLikeAMultiplier(double speed, string text) =>
        Assert.Equal(text, YtmBar.Shell.SettingsMenu.SpeedText(speed));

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
        var size = bars.Entries.Single(e => e.Text == "Размер и место");

        Assert.Equal(["Ширина блока", "Толщина полос", "Место на панели задач"], size.Children!.Select(c => c.Text));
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
        Assert.Equal([YtmBar.Shell.SettingsMenu.ThemeGroupTitle, YtmBar.Shell.SettingsMenu.LavaTitle], look.Parts![0].Entries.Select(e => e.Text));
        Assert.Equal(["Стекло в окне программы", "Лава за стеклом, как у виджета"], Flat(look.Parts![2].Entries).Where(e => e.Checked is not null).Select(e => e.Text));
        Assert.DoesNotContain(sections, s => s.Title == "Оформление");
    }

    // «Вернуть все настройки» сбрасывает всё, кроме последней песни, выключенного звука и автозапуска (12.11.2026).
    [Fact]
    public void Defaults_KeepSessionMuteAndAutostart()
    {
        var session = new LastSession("aaaaaaaaaaa", "", 42);
        var changed = new AppSettings { LastSession = session, LastMuted = true, StartWithWindows = false, GlassWidgets = false, BarsWidthDip = 300, HotkeyNext = "" };

        var reset = YtmBar.Shell.SettingsMenu.Defaults(changed);

        Assert.Equal(new AppSettings { LastSession = session, LastMuted = true, StartWithWindows = false }, reset);
    }

    [Fact]
    public void Reset_AsksFirst()
    {
        var store = new SettingsStore(TestFiles.File("reset"));
        store.Save(new AppSettings { BarsWidthDip = 300 });
        var service = new SettingsService(store);
        var menu = new YtmBar.Shell.SettingsMenu(service, () => { }, () => { }, () => { }, () => { }, () => { }, () => { }, _ => null, YtmBar.Shell.EditorScene.Empty);
        var asked = 0;
        menu.Confirm = _ => ++asked > 1;
        var reset = Flat(menu.Sections().Single(s => s.Title == menu.AboutSectionTitle).Entries).Single(e => e.Text == YtmBar.Shell.SettingsMenu.ResetTitle);

        reset.Click!();
        Assert.Equal(300, service.Current.BarsWidthDip);
        reset.Click!();
        Assert.Null(service.Current.BarsWidthDip);
    }

    // Сочетания клавиш — своим разделом, по группам; у каждого действия своя строка (12.11.2026).
    [Fact]
    public void Hotkeys_HaveOwnSectionWithEveryAction()
    {
        var section = Menu(new AppSettings()).Sections().Single(s => s.Title == YtmBar.Shell.SettingsMenu.HotkeysSectionTitle);
        var hotkeys = Flat(section.Entries).Where(e => e.IsHotkey).ToList();

        Assert.Equal(HotkeyMap.Actions.Select(a => a.Text), hotkeys.Select(e => e.Text));
        Assert.Equal("Ctrl+Alt+Space", hotkeys[0].Value);
        Assert.Equal(HotkeyMap.Actions.Select(a => a.Group).Distinct(), section.Entries.Skip(1).Select(e => e.Text));
        Assert.DoesNotContain(Flat(Menu(new AppSettings()).Sections().Single(s => s.Title == "Воспроизведение").Entries), e => e.IsHotkey);
    }

    [Fact]
    public void Hotkeys_TurnedOff_DisableRows()
    {
        var section = Menu(new AppSettings { HotkeysEnabled = false }).Sections().Single(s => s.Title == YtmBar.Shell.SettingsMenu.HotkeysSectionTitle);

        Assert.All(Flat(section.Entries).Where(e => e.IsHotkey), e => Assert.False(e.Enabled));
    }

    // Таймер сна — выпадающий список с готовыми и своими вариантами (просьба владельца 12.11.2026).
    [Fact]
    public void SleepTimer_IsADropdownWithCustomChoices()
    {
        var timer = new SleepTimer();
        var menu = MenuWithSleep(new AppSettings { SleepCustomMinutes = 37 }, timer);
        var dropdown = Flat(Playback(menu).Entries).Single(e => e.Look == YtmBar.Shell.ChoiceLook.Dropdown && e.Text == "Остановить музыку");

        Assert.Contains("Выключен", dropdown.Children!.Select(c => c.Text));
        Assert.Contains(YtmBar.Shell.SettingsMenu.SleepCustomTitle, dropdown.Children!.Select(c => c.Text));
        Assert.Equal("Выключен", dropdown.Children!.Single(c => c.Checked == true).Text);

        dropdown.Children!.Single(c => c.Text == YtmBar.Shell.SettingsMenu.SleepCustomTitle).Click!();

        Assert.Equal((SleepChoice.Minutes, 37), (timer.Choice, timer.Amount));
        var after = Flat(Playback(menu).Entries).ToList();
        Assert.Equal(YtmBar.Shell.SettingsMenu.SleepCustomTitle, after.Single(e => e.Text == "Остановить музыку").Children!.Single(c => c.Checked == true).Text);
        Assert.NotNull(after.Single(e => e.Text == "Через сколько минут").Number);
    }

    [Fact]
    public void SleepTimer_SeveralTracks_ShowsCountBox()
    {
        var timer = new SleepTimer();
        var menu = MenuWithSleep(new AppSettings { SleepCustomTracks = 4 }, timer);

        Flat(Playback(menu).Entries).Single(e => e.Text == "Остановить музыку").Children!
            .Single(c => c.Text == YtmBar.Shell.SettingsMenu.SleepTracksTitle).Click!();

        Assert.Equal((SleepChoice.Tracks, 4), (timer.Choice, timer.Amount));
        Assert.Equal(4, Flat(Playback(menu).Entries).Single(e => e.Text == "Сколько песен доиграть").Number!.Value);
    }

    private static YtmBar.Shell.SettingsSection Playback(YtmBar.Shell.SettingsMenu menu) =>
        menu.Sections().Single(s => s.Title == YtmBar.Shell.SettingsMenu.PlaybackSectionTitle);

    private static YtmBar.Shell.SettingsMenu MenuWithSleep(AppSettings settings, SleepTimer timer)
    {
        var store = new SettingsStore(TestFiles.File("sleep"));
        store.Save(settings);
        return new YtmBar.Shell.SettingsMenu(new SettingsService(store), () => { }, () => { }, () => { }, () => { }, () => { }, () => { }, _ => null,
            YtmBar.Shell.EditorScene.Empty, new YtmBar.Shell.SleepControl(timer, () => "a"));
    }

    // Ползунки вместо кнопок-вариантов: во вкладке у визуализатора и тем нет сегментов (просьба владельца 10.11.2026).
    [Fact]
    public void Tab_HasSlidersInsteadOfSegments()
    {
        foreach (var glass in new[] { true, false })
        {
            var entries = Menu(new AppSettings { GlassWidgets = glass }).Sections().SelectMany(s => s.AllEntries).SelectMany(e => Flat([e])).ToList();
            var segments = entries.Where(e => e is { Choice: true, Look: YtmBar.Shell.ChoiceLook.Auto } && e.Children!.Any(c => c.Swatch is null && c.Click is not null && c.Checked is not null)).ToList();

            Assert.Empty(segments.Select(e => e.Text));
            Assert.Contains(entries, e => e.Text == "Скругление углов" && e.Slider is not null);
        }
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
        var themes = look.Parts![0].Entries[0].Children![0];
        // Ползунки выбранной темы — в той же карточке.
        Assert.Contains(look.Parts![0].Entries[0].Children!, e => e.Text == "Заметность блока");

        Assert.True(themes.Choice);
        // Стандартная — первая (просьба владельца 12.11.2026).
        Assert.Equal(["Стандартная", "Стеклянная"], themes.Children!.Select(c => c.Text));
        Assert.Equal([true, false], themes.Children!.Select(c => c.Checked == true));
    }
}

public sealed class BlockThemeTests
{
    // Кисти в ресурсах окна замораживаются (падало 01.11.2026). Лава под стеклом — живая картинка: и в ресурсах, и на блоке
    // она должна оставаться незамороженной и принимать новые кадры и цвета после смены вида.
    [Fact]
    public void BlockLook_KeepsLavaAliveInResources()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var theme = BlockTheme.From(new AppSettings { GlassLava = true });
                var host = new System.Windows.Controls.Border { Width = 200, Height = 40 };
                var first = YtmBar.Shell.BlockLook.Create(theme, [new Rgb(255, 0, 0)], System.Windows.Media.Colors.White);
                host.Resources["Block"] = first.Block;
                host.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "Block");
                host.Measure(new System.Windows.Size(200, 40));
                host.Arrange(new System.Windows.Rect(0, 0, 200, 40));
                var second = YtmBar.Shell.BlockLook.Create(theme, [], System.Windows.Media.Colors.White);
                host.Resources["Block"] = second.Block;
                host.Resources["BlockHover"] = second.BlockHover;
                var lava = YtmBar.Shell.LavaSurface.Widget;
                lava.SetColors(LavaPalettes.Preset(LavaPalette.Purple));
                lava.SetColors(LavaPalettes.Preset(LavaPalette.Classic));
                Assert.False(lava.Bitmap.IsFrozen);
                Assert.False(second.Block.IsFrozen);
                // Кисть блока с лавой нельзя заморозить: иначе замёрзла бы и картинка, и следующий кадр упал бы.
                Assert.False(second.Block.CanFreeze);
                Assert.False(second.BlockHover.CanFreeze);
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

    // Шары не растягиваются: блок любой формы берёт из картинки кусок той же формы (11.11.2026 в узких блоках шары тянулись вширь).
    [Theory]
    [InlineData(1, 0.4, 0, 0.2, 1)]
    [InlineData(5, 0, 0, 1, 1)]
    [InlineData(10, 0, 0.5, 1, 0.5)]
    public void LavaBrush_KeepsBlobsRound(double aspect, double x, double y, double width, double height)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var view = YtmBar.Shell.LavaSurface.Widget.CreateBrush(1, aspect).Viewbox;
                Assert.Equal(x, view.X, 3);
                Assert.Equal(y, view.Y, 3);
                Assert.Equal(width, view.Width, 3);
                Assert.Equal(height, view.Height, 3);
                // Кусок картинки той же формы, что блок: ширина к высоте в пикселях картинки равна пропорциям блока.
                Assert.Equal(aspect, view.Width / view.Height * YtmBar.Shell.LavaSurface.WidgetAspect, 3);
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

    // Под визуализатором стекло без лавы (11.11.2026 лава под полосками и в свёрнутой кнопке выглядела странно).
    [Fact]
    public void BlockLook_PlainGlass_HasNoLava()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var look = YtmBar.Shell.BlockLook.Create(BlockTheme.From(new AppSettings { GlassLava = true }), [], System.Windows.Media.Colors.White);
                Assert.False(look.Block.CanFreeze);
                Assert.True(look.Plain.Block.IsFrozen);
                Assert.True(look.Plain.Hover.IsFrozen);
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
    public void BlockLook_WithoutLava_IsFrozen()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var look = YtmBar.Shell.BlockLook.Create(BlockTheme.From(new AppSettings { GlassTint = TintLevel.Off }), [], System.Windows.Media.Colors.White);
                Assert.True(look.Block.IsFrozen);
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
    public void Glass_ByDefault_HasSheenAndEdge_ButNoLava()
    {
        var theme = BlockTheme.From(new AppSettings());

        Assert.True(theme.Glass);
        Assert.True(theme.Sheen && theme.Edge);
        Assert.Null(YtmBar.Shell.BlockLook.LavaOpacity(theme.Lava));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Lava_IsAnOptionOfEitherTheme(bool glass)
    {
        var theme = BlockTheme.From(new AppSettings { GlassWidgets = glass, GlassLava = true, StandardLava = true });

        Assert.Equal(0.7, YtmBar.Shell.BlockLook.LavaOpacity(theme.Lava)!.Value, 3);
    }

    [Fact]
    public void Themes_KeepTheirOwnSettings()
    {
        var settings = new AppSettings { GlassCorners = CornerStyle.Capsule, StandardTint = TintLevel.Strong };

        Assert.Equal(20, BlockTheme.From(settings).Radius);
        Assert.Equal(100, BlockTheme.From(settings with { GlassWidgets = false }).Tint);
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
        var file = TestFiles.File("glass");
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
        var file = TestFiles.File("ontop");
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
