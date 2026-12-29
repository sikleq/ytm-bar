using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using YtmBar.Core;
using Entry = YtmBar.Shell.SettingsEntry;

namespace YtmBar.Shell;

/// <summary>
/// Пункты настроек и меню из них: тёмное WPF-меню у виджета, полосок и значка в трее (закрывается при клике в любом месте,
/// даже когда приложение не активно). Те же пункты показывает вкладка настроек в окне (<see cref="SettingsView"/>).
/// </summary>
public sealed class SettingsMenu(SettingsService settings, Action showWindow, Action exitApp, Action editBarsColors,
    Action showHistory, Action showSettings, Action openDataFolder, Func<BarsMode, FrameworkElement?> barsPreview, EditorScene scene,
    SleepControl? sleep = null, Func<double>? barsWidthLimit = null)
{
    /// <summary>Вкладка ловит новое сочетание клавиш: на это время прежние сочетания выключаются.</summary>
    public Action<bool> SuspendHotkeys { get; set; } = _ => { };

    /// <summary>Сочетание действия заняла другая программа (во вкладке — пометка у строки).</summary>
    public Func<HotkeyAction, bool> HotkeyBusy { get; set; } = _ => false;

    /// <summary>Раздел вкладки, под которым показана версия программы.</summary>
    public string AboutSectionTitle => "Программа";

    /// <summary>Раздел с рисунками виджета, всплывающего плеера, окна и визуализатора.</summary>
    public const string LookSectionTitle = "Кнопки и вид";

    public const string PlaybackSectionTitle = "Воспроизведение";

    /// <summary>Сочетания клавиш — своим разделом: 16 действий в общем списке «Воспроизведения» терялись (владелец, 12.11.2026).</summary>
    public const string HotkeysSectionTitle = "Горячие клавиши";

    /// <summary>Открыть меню у курсора (виджет). Меню собирается заново, чтобы галочки были свежими.</summary>
    public void ShowAtCursor() =>
        Open(WidgetEntries());

    /// <summary>Меню виджета: частые настройки вида, ниже — общий с треем низ.</summary>
    public IEnumerable<SettingsEntry> WidgetEntries() => SettingsEntries().Append(Entry.Separator).Concat(CommonEntries());

    /// <summary>Правый щелчок по полоскам: только их настройки.</summary>
    public void ShowBarsMenu() => Open(BarsEntries(settings.Current));

    /// <summary>Разделы вкладки настроек.</summary>
    public IReadOnlyList<SettingsSection> Sections()
    {
        var current = settings.Current;
        return
        [
            // Вся настройка вида одним разделом (просьба владельца 09.11.2026): у каждого места свой рисунок и свои пункты.
            // Отдельного раздела «Оформление» нет: тема блоков настраивается у виджета, под его рисунком (просьба 09.11.2026).
            new SettingsSection(LookSectionTitle, [], Icon: "Icon.DashboardCustomize", Parts:
            [
                // Блок громкости, перемотка и фильтры микса убираются перетаскиванием на полку, как кнопки (просьба владельца 09.11.2026).
                // Под выбором темы показаны настройки только выбранной (в меню по правому щелчку — обеих).
                new SettingsSection("Виджет",
                [
                    new Entry(ThemeGroupTitle, Children: [ThemeCards(current), .. current.GlassWidgets ? GlassTabEntries(current) : StandardTabEntries(current)]),
                    LavaGroup(current, underGlass: true),
                ], () => ButtonLayoutDrawings.Widget(settings, scene), Icon: "Icon.CallToAction"),
                new SettingsSection("Всплывающий плеер", [], () => ButtonLayoutDrawings.Flyout(settings, scene), Icon: "Icon.PictureInPictureAlt"),
                // Стекло окна работает только со стеклянной темой: со стандартной пункта нет.
                new SettingsSection("Окно программы", current.GlassWidgets ? [new Entry("Окно", Children: [GlassPageEntry(current), .. PageLavaEntries(current)])] : [],
                    () => ButtonLayoutDrawings.Page(settings, scene), Icon: "Icon.Web"),
                // Стиль выбирают плитки над пунктами: тот же выбор кнопками ниже был бы повтором.
                new SettingsSection("Визуализатор", BarsViewEntries(current), () => new BarsEditor(settings, barsPreview), Icon: "Icon.GraphicEq"),
            ]),
            new SettingsSection(PlaybackSectionTitle,
            [
                new Entry("Как играет", Children:
                [
                    Toggle("Включать клип, а не трек", current.ShowVideo, s => s with { ShowVideo = !s.ShowVideo })
                        with { Note = "Выключено — только звук, как в приложении на телефоне" },
                    Toggle("Мини-экран клипа поверх всех окон", current.MiniOnTop, s => s with { MiniOnTop = !s.MiniOnTop }),
                    Toggle("Блок громкости на панели задач", current.ShowVolumeBlock, s => s with { ShowVolumeBlock = !s.ShowVolumeBlock }),
                    Slider("Шаг громкости колесом мыши и клавишами", HotkeyMap.VolumeStepMin, HotkeyMap.VolumeStepMax, HotkeyMap.VolumeStepOf(current), 1,
                        v => $"{v:0} из 100", (s, v) => s with { HotkeyVolumeStep = (int)v }),
                ]),
                new Entry("Новая песня", Children:
                [
                    Toggle("Показывать карточку новой песни над панелью", current.TrackToast, s => s with { TrackToast = !s.TrackToast })
                        with { Note = "Обложка и название на несколько секунд. Не появляется поверх игры во весь экран" },
                    Slider("Сколько видна", TrackToast.MinSeconds, TrackToast.MaxSeconds, Math.Clamp(current.TrackToastSeconds, TrackToast.MinSeconds, TrackToast.MaxSeconds), 1,
                        v => $"{v:0} с", (s, v) => s with { TrackToastSeconds = (int)v }) with { Enabled = current.TrackToast },
                ]),
                .. SleepTabEntries(current),
            ], Icon: "Icon.PlayCircle"),
            new SettingsSection(HotkeysSectionTitle, HotkeyEntries(current), Icon: "Icon.Keyboard"),
            new SettingsSection(AboutSectionTitle,
            [
                new Entry("Запуск", Children: [AutostartEntry(current)]),
                new Entry("История и файлы", Children:
                [
                    new Entry("История действий", Click: showHistory),
                    new Entry("Папка с журналом и настройками", Click: openDataFolder),
                ]),
                new Entry("Настройки", Children:
                [
                    new Entry(ResetTitle, Verb: "Вернуть", Click: ResetAll, Note: "Вход в аккаунт, последняя песня и автозапуск останутся"),
                ]),
            ], Icon: "Icon.Info"),
        ];
    }

    /// <summary>
    /// Меню значка в трее: сверху песня и управление плеером (<paramref name="head"/>, текст «-» — разделитель),
    /// ниже «Настройки» и общие пункты. То же тёмное меню, что у виджета.
    /// </summary>
    public void ShowTrayMenu(IEnumerable<TrayItem> head) => Open(TrayEntries(head));

    public const string TraySettingsTitle = "Настройки";

    /// <summary>Пункты меню трея. «Настройки» сразу открывают вкладку настроек, без подменю (просьба владельца 11.11.2026).</summary>
    public IEnumerable<SettingsEntry> TrayEntries(IEnumerable<TrayItem> head) =>
        head.Select(h => h.Text == "-" ? Entry.Separator : new Entry(h.Text, Click: h.Click, Enabled: h.Enabled, Note: h.Note))
            .Append(Entry.Separator)
            .Concat(CommonEntries());

    // Низ обоих меню одинаковый: то же место для тех же пунктов (макеты 29.12.2026).
    private IEnumerable<Entry> CommonEntries() =>
    [
        .. SleepMenuEntries(),
        new Entry("История действий", Click: showHistory),
        new Entry(TraySettingsTitle, Click: showSettings),
        new Entry("Открыть YTM Bar", Click: showWindow),
        new Entry("Выход", Click: exitApp),
    ];

    private static void Open(IEnumerable<SettingsEntry> entries)
    {
        var menu = new ContextMenu
        {
            Style = (Style)Application.Current.FindResource("DarkContextMenu"),
            Placement = PlacementMode.MousePoint,
            StaysOpen = false,
        };
        PopupInk.Fill(menu.Resources, SystemTheme.IsTaskbarLight());
        foreach (var entry in entries)
            menu.Items.Add(ToWpf(entry));
        menu.IsOpen = true;
        MenuCloser.Attach(menu);
    }

    /// <summary>Окно «История действий» (пункт меню трея).</summary>
    public void ShowHistory() => showHistory();

    private IEnumerable<Entry> SettingsEntries()
    {
        var current = settings.Current;
        yield return new Entry("Визуализатор", Children: BarsEntries(current));
        yield return ThemeGroup(current);
        yield return Toggle("Блок громкости на панели", current.ShowVolumeBlock, s => s with { ShowVolumeBlock = !s.ShowVolumeBlock });
        yield return Toggle("Включать клип, а не трек", current.ShowVideo, s => s with { ShowVideo = !s.ShowVideo });
    }

    public const string ThemeChoiceTitle = "Тема блоков на панели задач";
    /// <summary>Карточка вкладки: выбор темы и ползунки выбранной.</summary>
    public const string ThemeGroupTitle = "Тема блоков";
    public const string ResetTitle = "Вернуть все настройки по умолчанию";

    /// <summary>Страница программы на GitHub: ссылка внизу списка разделов вкладки.</summary>
    public const string RepoUrl = "https://github.com/sikleq/ytm-bar";

    /// <summary>Спросить подтверждение у человека (вкладка подставляет своё окно; без него — без вопроса не сбрасываем).</summary>
    public Func<string, bool> Confirm { get; set; } = _ => false;

    // Сброс всего, кроме входа (он не в настройках), последней песни, выключенного звука и автозапуска.
    private void ResetAll()
    {
        if (!Confirm("Вернуть все настройки по умолчанию? Кнопки, вид, горячие клавиши и таймер сбросятся."))
            return;
        settings.Update(s => Defaults(s));
        Log.Info("Настройки сброшены к исходным");
    }

    public static AppSettings Defaults(AppSettings s) =>
        new() { LastSession = s.LastSession, LastMuted = s.LastMuted, StartWithWindows = s.StartWithWindows };
    public const string SleepTitle = "Таймер сна";
    public const string SleepCustomTitle = "Своё время";
    public const string SleepTracksTitle = "Через несколько песен";
    public const string PeaksTitle = "Точки, медленно падающие с верха столбиков";

    // Таймер на время: готовые варианты списка (минуты и подпись).
    private static readonly (int Minutes, string Text)[] SleepPresets =
    [
        (15, "15 минут"), (30, "30 минут"), (45, "45 минут"), (60, "1 час"), (90, "1,5 часа"), (120, "2 часа"),
    ];

    // Выбрано «Своё время», даже если число совпало с готовым вариантом: поле числа не должно пропадать под рукой.
    private bool _sleepCustom;

    private void StartSleep(SleepChoice choice, int amount, bool custom)
    {
        _sleepCustom = custom;
        sleep?.Timer.Set(choice, amount, DateTime.Now, sleep.VideoId());
    }

    // Меню у виджета: готовые варианты и своё время из вкладки. Таймер живёт до выхода из программы, в настройках не хранится.
    private IEnumerable<Entry> SleepMenuEntries()
    {
        if (sleep is null)
            yield break;
        var timer = sleep.Timer;
        var current = settings.Current;
        var left = timer.Remaining(DateTime.Now) is { } remaining ? $", осталось {Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes))} мин" : "";
        var options = new List<Entry> { new("Выключен", timer.Choice == SleepChoice.Off, () => timer.Stop(DateTime.Now)) };
        options.AddRange(SleepPresets.Where(p => p.Minutes is 15 or 30 or 60).Select(p =>
            new Entry(p.Text, timer is { Choice: SleepChoice.Minutes } && timer.Amount == p.Minutes, () => StartSleep(SleepChoice.Minutes, p.Minutes, false))));
        options.Add(new Entry($"{SleepCustomTitle}: {current.SleepCustomMinutes} мин", timer.Choice == SleepChoice.Minutes && timer.Amount == current.SleepCustomMinutes
            && current.SleepCustomMinutes is not (15 or 30 or 60), () => StartSleep(SleepChoice.Minutes, current.SleepCustomMinutes, true)));
        options.Add(new Entry("До конца песни", timer is { Choice: SleepChoice.Tracks, Amount: 1 }, () => StartSleep(SleepChoice.Tracks, 1, false)));
        yield return new Entry(SleepTitle + left, Choice: true, Children: options);
    }

    // Вкладка: выпадающий список с готовыми вариантами, своим временем и счётом песен; поле числа — у своих вариантов.
    private IEnumerable<Entry> SleepTabEntries(AppSettings current)
    {
        if (sleep is null)
            yield break;
        var timer = sleep.Timer;
        var now = DateTime.Now;
        var custom = timer.Choice == SleepChoice.Minutes && (_sleepCustom || SleepPresets.All(p => p.Minutes != timer.Amount));
        var tracks = timer is { Choice: SleepChoice.Tracks, Amount: > 1 };
        var options = new List<Entry> { new("Выключен", timer.Choice == SleepChoice.Off, () => { _sleepCustom = false; timer.Stop(DateTime.Now); }) };
        options.AddRange(SleepPresets.Select(p => new Entry(p.Text, !custom && timer.Choice == SleepChoice.Minutes && timer.Amount == p.Minutes,
            () => StartSleep(SleepChoice.Minutes, p.Minutes, false))));
        options.Add(new Entry("До конца песни", timer is { Choice: SleepChoice.Tracks, Amount: 1 }, () => StartSleep(SleepChoice.Tracks, 1, false)));
        options.Add(new Entry(SleepTracksTitle, tracks, () => StartSleep(SleepChoice.Tracks, Math.Max(2, current.SleepCustomTracks), false)));
        options.Add(new Entry(SleepCustomTitle, custom, () => StartSleep(SleepChoice.Minutes, current.SleepCustomMinutes, true)));
        var status = timer.Choice switch
        {
            SleepChoice.Minutes when timer.Remaining(now) is { } left => $"Пауза в {now + left:HH:mm}",
            SleepChoice.Tracks when timer.TracksLeft is 1 => "Пауза, когда закончится эта песня",
            SleepChoice.Tracks when timer.TracksLeft is { } n => $"Осталось песен: {n}",
            _ => null,
        };
        var entries = new List<Entry> { new("Остановить музыку", Choice: true, Look: ChoiceLook.Dropdown, Status: status,
            Note: status is null ? "Музыка встанет на паузу сама. После перезапуска программы таймер выключен" : "После перезапуска программы таймер выключен",
            Children: options) };
        if (custom)
        {
            entries.Add(new Entry("Через сколько минут", Number: new SettingsNumber(1, SleepTimer.MaxMinutes, current.SleepCustomMinutes, "мин", v =>
            {
                settings.Update(s => s with { SleepCustomMinutes = v });
                StartSleep(SleepChoice.Minutes, v, true);
            })));
        }
        if (tracks)
        {
            entries.Add(new Entry("Сколько песен доиграть", Number: new SettingsNumber(2, SleepTimer.MaxTracks, timer.Amount, "песен", v =>
            {
                settings.Update(s => s with { SleepCustomTracks = v });
                StartSleep(SleepChoice.Tracks, v, false);
            })));
        }
        entries.Add(Toggle("Плавно затихать перед паузой", current.SleepFade, s => s with { SleepFade = !s.SleepFade })
            with { Note = "Только у таймера на время. Громкость потом возвращается" });
        entries.Add(Slider("Сколько затихать", SleepTimer.MinFadeSeconds, SleepTimer.MaxFadeSeconds,
            Math.Clamp(current.SleepFadeSeconds, SleepTimer.MinFadeSeconds, SleepTimer.MaxFadeSeconds), 5, v => $"{v:0} с",
            (s, v) => s with { SleepFadeSeconds = (int)v }) with { Enabled = current.SleepFade });
        yield return new Entry(SleepTitle, Children: entries);
    }

    // Сочетания по группам, каждая своей карточкой; сверху — общий выключатель и «как было». Шаг громкости и перемотки —
    // в карточке своей группы.
    private IReadOnlyList<Entry> HotkeyEntries(AppSettings current)
    {
        var on = current.HotkeysEnabled;
        var list = new List<Entry>
        {
            new("Сочетания клавиш", Children:
            [
                Toggle("Работают в любой программе", on, s => s with { HotkeysEnabled = !s.HotkeysEnabled })
                    with { Note = "Даже когда окно закрыто или впереди игра. Щёлкните по клавише и нажмите новое сочетание: Backspace убирает его, Esc отменяет" },
                new Entry("Вернуть все сочетания по умолчанию", Verb: "Вернуть", Click: () => settings.Update(HotkeyMap.Reset)),
            ]),
        };
        foreach (var group in HotkeyMap.Actions.GroupBy(a => a.Group))
        {
            var rows = group.Select(a =>
            {
                var value = HotkeyMap.Get(current, a.Action);
                var note = a.Action == HotkeyAction.SleepTimer ? $"На своё время из «Воспроизведения»: {current.SleepCustomMinutes} мин" : null;
                return new Entry(a.Text, Enabled: on, Value: value, Busy: on && value.Length > 0 && HotkeyBusy(a.Action), Note: note,
                    Capture: v => settings.Update(s => HotkeyMap.Set(s, a.Action, v)));
            }).ToList();
            if (group.Key == HotkeyMap.Music)
                rows.Add(Slider("Перемотка за одно нажатие", HotkeyMap.SeekStepMin, HotkeyMap.SeekStepMax, HotkeyMap.SeekStepOf(current), 5,
                    v => $"{v:0} с", (s, v) => s with { HotkeySeekStep = (int)v }));
            list.Add(new Entry(group.Key, Children: rows));
        }
        return list;
    }

    // Меню по правому щелчку: прежние варианты, теперь как готовые числа.
    private IReadOnlyList<SettingsEntry> BarsEntries(AppSettings current) =>
        [
            StyleGroup(current.BarsMode),
            ColorGroup(current.BarsPalette),
            Presets("Ширина", Tuning.BarsWidth(current), (s, v) => s with { BarsWidthDip = v },
                (64, "Узкие"), (104, "Средние"), (164, "Широкие")),
            new Entry("Тонкая настройка", Children:
            [
                Presets("Толщина полос", Tuning.BarWidth(current), (s, v) => s with { BarsBarWidth = v }, (2, "Тонкие"), (3, "Обычные"), (4, "Толстые")),
                Presets("Чувствительность", Tuning.Gain(current), (s, v) => s with { BarsGainPercent = v }, (75, "Спокойнее"), (100, "Обычная"), (135, "Сильнее")),
                Toggle(PeaksTitle, current.BarsPeaks, s => s with { BarsPeaks = !s.BarsPeaks }),
                Toggle("Свечение линий", current.BarsGlow, s => s with { BarsGlow = !s.BarsGlow }),
            ]),
            PlacementGroup(current.BarsPlacement),
            Entry.Separator,
            Toggle("Уменьшить", current.BarsCollapsed, s => s with { BarsCollapsed = !s.BarsCollapsed }),
        ];

    // Во вкладке: стиль выбирают плитки, «Уменьшить» — кнопка в углу рисунка (BarsEditor). Размеры вместе, звук и эффекты вместе
    // (просьба владельца 09.11.2026). Числа — ползунками (10.11.2026); ширина не больше свободного места на панели.
    private IReadOnlyList<SettingsEntry> BarsViewEntries(AppSettings current)
    {
        var limit = Math.Max(Tuning.BarsWidth(current), Math.Min(Tuning.BarsWidthMax, barsWidthLimit?.Invoke() ?? Tuning.BarsWidthMax));
        var width = Slider("Ширина блока", Tuning.BarsWidthMin, Math.Floor(limit), Tuning.BarsWidth(current), 4, v => $"{v:0} пикс.",
            (s, v) => s with { BarsWidthDip = v });
        var place = PlacementGroup(current.BarsPlacement) with { Look = ChoiceLook.Dropdown, Text = "Место на панели задач" };
        if (current.BarsMode == BarsMode.Lava)
            return [LavaGroup(current, underGlass: false), new Entry("Размер и место", Children: [width, place])];
        return
        [
            new Entry("Цвет полос", Children: [ColorSwatches(current)]),
            new Entry("Размер и место", Children:
            [
                width,
                Slider("Толщина полос", Tuning.BarWidthMin, Tuning.BarWidthMax, Tuning.BarWidth(current), 1, v => $"{v:0} пикс.",
                    (s, v) => s with { BarsBarWidth = v }),
                place,
            ]),
            new Entry("Звук и эффекты", Children:
            [
                Slider("Чувствительность", Tuning.GainMin, Tuning.GainMax, Tuning.Gain(current), 5, v => $"{v:0} %",
                    (s, v) => s with { BarsGainPercent = v }),
                Toggle(PeaksTitle, current.BarsPeaks, s => s with { BarsPeaks = !s.BarsPeaks }) with { Note = "Эквалайзер и сегменты LED" },
                Toggle("Свечение линий", current.BarsGlow, s => s with { BarsGlow = !s.BarsGlow }) with { Note = "Волна и осциллограф" },
            ]),
        ];
    }

    public const string LavaTitle = "Лава";
    public const string LavaColorsTitle = "Цвет лавы";
    public const string LavaSpeedTitle = "Скорость";
    public const string LavaVisibleTitle = "Насколько видна";

    /// <summary>
    /// Лава: готовая лампа или свои цвета шариков, воды и фона, скорость. Под стеклом ещё «насколько видна» и движение;
    /// у визуализатора «Лава» эти два пункта не нужны: лава там во весь блок и движется, пока играет музыка.
    /// </summary>
    private Entry LavaGroup(AppSettings current, bool underGlass)
    {
        var entries = new List<Entry>();
        if (underGlass)
        {
            // Лава — дополнение к любой теме, своим выключателем у каждой (просьба владельца 12.11.2026). Выключена — других пунктов нет.
            var on = current.GlassWidgets ? current.GlassLava : current.StandardLava;
            entries.Add(Toggle("Лава под блоками на панели", on, s => s.GlassWidgets ? s with { GlassLava = !s.GlassLava } : s with { StandardLava = !s.StandardLava })
                with { Note = "Капли воска медленно всплывают под виджетом, громкостью и визуализатором" });
            if (!on)
                return new Entry(LavaTitle, Children: entries);
            entries.Add(Slider(LavaVisibleTitle, 5, 100, Math.Max(5, Tuning.LavaVisibility(current)), 5, v => $"{v:0} %",
                (s, v) => s with { GlassTintPercent = v }));
        }
        entries.Add(new Entry(LavaColorsTitle, Choice: true, Children: LavaPalettes.Choices
            .Select(c => new Entry(c.Text, current.LavaPalette == c.Palette,
                () => settings.Update(s => s with { LavaPalette = c.Palette }), Swatch: LavaSwatch(current, c.Palette), Plus: c.Palette == LavaPalette.Custom))
            .ToList()));
        if (current.LavaPalette == LavaPalette.Custom)
        {
            var custom = LavaPalettes.Custom(current);
            entries.Add(new Entry("Шарики", Color: custom.Wax, PickColor: c => settings.Update(s => s with { LavaWax = c.ToHex() })));
            entries.Add(new Entry("Вода", Color: custom.Liquid, PickColor: c => settings.Update(s => s with { LavaLiquid = c.ToHex() })));
            entries.Add(new Entry("Фон", Color: custom.Background, PickColor: c => settings.Update(s => s with { LavaBackground = c.ToHex() })));
        }
        entries.Add(new Entry(LavaSpeedTitle, Slider: new SettingsSlider(LavaPalettes.MinSpeed, LavaPalettes.MaxSpeed,
            LavaPalettes.Speed(current), 0.05, SpeedText, v => settings.Update(s => s with { LavaSpeed = Math.Round(v, 2) }))));
        if (underGlass)
            entries.Add(Toggle("Движется, пока играет музыка", current.GlassMotion, s => s with { GlassMotion = !s.GlassMotion }));
        return new Entry(LavaTitle, Children: entries);
    }

    // Образец лампы: шарик воска на воде, сверху фон. «Из обложки» — в цветах песни, что играет сейчас: в постоянных цветах
    // владелец его не узнал и спрашивал настройку «под цвет обложки» (11.11.2026).
    private IReadOnlyList<Rgb> LavaSwatch(AppSettings current, LavaPalette palette)
    {
        var colors = palette switch
        {
            LavaPalette.Custom => LavaPalettes.Custom(current),
            LavaPalette.Cover => LavaPalettes.FromCover(scene.Look()?.CoverColors ?? []),
            _ => LavaPalettes.Preset(palette),
        };
        return [colors.Wax, colors.Liquid, colors.Background];
    }

    public static string SpeedText(double speed) =>
        "×" + speed.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));

    private Entry PlacementGroup(BarsPlacement current) =>
        Group("Место", current, (s, v) => s with { BarsPlacement = v },
            (BarsPlacement.NearTray, "У трея"),
            (BarsPlacement.NextToWidget, "Рядом с виджетом"),
            (BarsPlacement.Hidden, "Не показывать"));

    // Задержали курсор на стиле: рядом живой блок в этом стиле.
    /// <summary>Стили визуализатора по порядку, с названиями для меню и галереи.</summary>
    public static readonly IReadOnlyList<(BarsMode Mode, string Text)> BarsStyles =
    [
        (BarsMode.Bars, "Столбики от середины"),
        (BarsMode.BarsBottom, "Эквалайзер"),
        (BarsMode.Spectrum, "Спектр"),
        (BarsMode.Wave, "Волна"),
        (BarsMode.Led, "Сегменты LED"),
        (BarsMode.Scope, "Осциллограф"),
        (BarsMode.Glow, "Огни"),
        (BarsMode.Sparks, "Искры"),
        (BarsMode.Lava, "Лава"),
    ];

    private Entry StyleGroup(BarsMode current)
    {
        return new Entry("Стиль", Choice: true, Children: BarsStyles
            .Select(s => new Entry(s.Text, current == s.Mode, () => settings.Update(x => x with { BarsMode = s.Mode }), Preview: () => barsPreview(s.Mode)))
            .ToList());
    }

    // Тема — две карточки с рисунком блока в этой теме (просьба владельца 10.11.2026). Настройки каждой темы свои и не сбрасываются.
    // Стандартная первой (просьба владельца 12.11.2026); лава — не часть темы, а дополнение к любой из них.
    private Entry ThemeCards(AppSettings current) => new(ThemeChoiceTitle, Choice: true, Look: ChoiceLook.Cards, Children:
    [
        new Entry("Стандартная", !current.GlassWidgets, () => settings.Update(s => s with { GlassWidgets = false }),
            Preview: () => ThemePreview(current with { GlassWidgets = false }), Note: "Плоский блок, как кнопки панели"),
        new Entry("Стеклянная", current.GlassWidgets, () => settings.Update(s => s with { GlassWidgets = true }),
            Preview: () => ThemePreview(current with { GlassWidgets = true }), Note: "Прозрачное стекло с бликом"),
    ]);

    // Блок виджета в этой теме на полосе цвета панели задач: обложка-квадрат и название песни.
    private FrameworkElement ThemePreview(AppSettings s)
    {
        var theme = BlockTheme.From(s);
        var look = BlockLook.Create(theme, scene.Look()?.CoverColors ?? [], System.Windows.Media.Colors.White);
        var state = scene.State();
        var cover = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(theme.CoverRadius),
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            Margin = new Thickness(6, 0, 8, 0),
        };
        var title = new TextBlock
        {
            Text = state.HasTrack ? state.Title : "Название песни",
            Foreground = System.Windows.Media.Brushes.White,
            FontSize = 12,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var block = new Border
        {
            Width = 160,
            Height = 40,
            CornerRadius = new CornerRadius(theme.Radius),
            Background = look.Plain.Block,
            BorderBrush = look.Edge,
            BorderThickness = new Thickness(look.Edge is null ? 0 : 1),
            Child = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { cover, title } },
        };
        // Лава под блоком — неподвижным кадром той же лампы: видно, как тема смотрится с ней.
        if (BlockLook.LavaOpacity(theme.Lava) is { } lavaOpacity)
        {
            var still = PageLava.Still(LavaPalettes.For(s, scene.Look()?.CoverColors ?? []), page: false, 320, 80);
            var under = new Border
            {
                Width = 160,
                Height = 40,
                CornerRadius = new CornerRadius(theme.Radius),
                Background = new System.Windows.Media.ImageBrush(still) { Stretch = System.Windows.Media.Stretch.Fill, Opacity = lavaOpacity },
            };
            return new Border
            {
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x1C, 0x1C, 0x22)),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 4, 12, 4),
                Child = new Grid { Children = { under, block } },
            };
        }
        return new Border
        {
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x1C, 0x1C, 0x22)),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 4, 12, 4),
            Child = block,
        };
    }

    // Меню у виджета: тема и настройки обеих, готовыми вариантами.
    private Entry ThemeGroup(AppSettings current) => new("Оформление", Children:
    [
        new Entry("Стеклянная тема", current.GlassWidgets, () => settings.Update(s => s with { GlassWidgets = true })),
        new Entry("Стандартная тема", !current.GlassWidgets, () => settings.Update(s => s with { GlassWidgets = false })),
        Entry.Separator,
        new Entry("Настроить стеклянную", Children:
        [
            Toggle("Лава под стеклом", current.GlassLava, s => s with { GlassLava = !s.GlassLava }),
            Presets("Насколько видна лава", Tuning.LavaVisibility(current), (s, v) => s with { GlassTintPercent = v },
                (33, "Слабо"), (67, "Средне"), (100, "Ярко")),
            Presets("Толщина стекла", Tuning.Fill(current, true), (s, v) => s with { GlassFillPercent = v }, (0, "Тонкое"), (50, "Среднее"), (100, "Толстое")),
            CornersPresets(Tuning.Radius(current, true), (s, v) => s with { GlassRadius = v }),
            Toggle("Блик", current.GlassSheen, s => s with { GlassSheen = !s.GlassSheen }),
            Toggle("Светлый контур", current.GlassEdge, s => s with { GlassEdge = !s.GlassEdge }),
            Toggle("Лава движется, пока играет музыка", current.GlassMotion, s => s with { GlassMotion = !s.GlassMotion }),
            GlassPageEntry(current),
        ]),
        new Entry("Настроить стандартную", Children:
        [
            Presets("Оттенок обложки", Tuning.Tint(current, false), (s, v) => s with { StandardTintPercent = v },
                (0, "Выключен"), (33, "Слабый"), (67, "Средний"), (100, "Сильный")),
            Presets("Заметность блока", Tuning.Fill(current, false), (s, v) => s with { StandardFillPercent = v }, (0, "Лёгкая"), (50, "Средняя"), (100, "Плотная")),
            CornersPresets(Tuning.Radius(current, false), (s, v) => s with { StandardRadius = v }),
        ]),
    ]);

    private IReadOnlyList<SettingsEntry> GlassTabEntries(AppSettings current) =>
    [
        Slider("Толщина стекла", 0, 100, Tuning.Fill(current, true), 5, v => $"{v:0} %", (s, v) => s with { GlassFillPercent = v }),
        CornersSlider(Tuning.Radius(current, true), (s, v) => s with { GlassRadius = v }),
        Toggle("Блик", current.GlassSheen, s => s with { GlassSheen = !s.GlassSheen }) with { Note = "Светлая полоса в верхней части блока" },
        Toggle("Светлый контур", current.GlassEdge, s => s with { GlassEdge = !s.GlassEdge }),
    ];

    private Entry GlassPageEntry(AppSettings current) =>
        Toggle("Стекло в окне программы", current.GlassPage, s => s with { GlassPage = !s.GlassPage });

    // Под стеклом окна — лава виджета (её цвета и скорость в карточке «Лава» у виджета) или размытая обложка. Рисунок выше
    // показывает, как это будет выглядеть (просьба владельца 12.11.2026).
    private IEnumerable<Entry> PageLavaEntries(AppSettings current)
    {
        var can = current is { GlassPage: true, GlassLava: true };
        yield return Toggle("Лава за стеклом, как у виджета", current.PageLava, s => s with { PageLava = !s.PageLava }) with
        {
            Enabled = can,
            Note = current.GlassLava ? "Цвета и скорость — из карточки «Лава» у виджета. Выключено — размытая обложка" : "Сначала включите лаву у виджета",
        };
        yield return Slider("Насколько видна", 10, 100, Math.Clamp(current.PageLavaPercent, 10, 100), 5, v => $"{v:0} %",
            (s, v) => s with { PageLavaPercent = v }) with { Enabled = can && current.PageLava };
    }

    private IReadOnlyList<SettingsEntry> StandardTabEntries(AppSettings current) =>
    [
        Slider("Оттенок обложки", 0, 100, Tuning.Tint(current, false), 5, v => v < 0.5 ? "Выключен" : $"{v:0} %", (s, v) => s with { StandardTintPercent = v }),
        Slider("Заметность блока", 0, 100, Tuning.Fill(current, false), 5, v => $"{v:0} %", (s, v) => s with { StandardFillPercent = v }),
        CornersSlider(Tuning.Radius(current, false), (s, v) => s with { StandardRadius = v }),
    ];

    // Скругление: радиус в пикселях, крайнее правое положение — капсула (просьба владельца 10.11.2026).
    private Entry CornersSlider(double current, Func<AppSettings, double, AppSettings> set) =>
        Slider("Скругление углов", Tuning.RadiusMin, Tuning.RadiusCapsule, current, 1,
            v => v >= Tuning.RadiusCapsule ? "Капсула" : $"{v:0} пикс.", set);

    private Entry CornersPresets(double current, Func<AppSettings, double, AppSettings> set) =>
        Presets("Углы", current, set, (6, "Малое скругление"), (9, "Среднее скругление"), (Tuning.RadiusCapsule, "Капсула"));

    // Меню по правому щелчку: «Свои цвета…» не просто выбирает палитру, а открывает окно выбора цветов.
    private Entry ColorGroup(BarsPalette current)
    {
        var group = Group("Цвет", current, (s, v) => s with { BarsPalette = v },
            (BarsPalette.Accent, "Цвет акцента Windows"),
            (BarsPalette.Mono, "Как текст панели"),
            (BarsPalette.Cover, "Из обложки"));
        var custom = new Entry("Свои цвета…", current == BarsPalette.Custom, editBarsColors);
        return group with { Children = [.. group.Children!, custom] };
    }

    // Вкладка: цвет полос — кружки-образцы в цветах каждого варианта, «+» открывает свои цвета (просьба владельца 10.11.2026).
    private Entry ColorSwatches(AppSettings current)
    {
        var accent = SystemTheme.AccentColor();
        var cover = scene.Look()?.CoverColors is { Count: > 0 } c ? c : [new Rgb(0xFF, 0x5C, 0x93), new Rgb(0xFF, 0xB3, 0x5C)];
        var custom = ColorSpread.Parse(current.BarsCustomColors).Colors;
        Entry Option(BarsPalette palette, string text, IReadOnlyList<Rgb> colors) =>
            new(text, current.BarsPalette == palette, () => settings.Update(s => s with { BarsPalette = palette }), Swatch: colors, Stripes: true);
        return new Entry("Готовые и свои", Choice: true, Children:
        [
            Option(BarsPalette.Accent, "Цвет акцента Windows", [new Rgb(accent.R, accent.G, accent.B)]),
            Option(BarsPalette.Mono, "Как текст панели", [new Rgb(0xF2, 0xF2, 0xF2)]),
            Option(BarsPalette.Cover, "Из обложки", cover.Take(4).ToList()),
            .. custom.Count > 0 ? [Option(BarsPalette.Custom, "Свои цвета", custom)] : Array.Empty<Entry>(),
            new Entry("Свои цвета: изменить или добавить", Click: editBarsColors),
        ]);
    }

    // Галочка показывает, запустит ли Windows программу на самом деле: выключение в диспетчере задач или
    // в «Параметрах» главнее нашей настройки. Включение отсюда снимает и запрет Windows — это выбор самого человека.
    private Entry AutostartEntry(AppSettings current)
    {
        var blocked = Autostart.IsBlockedByWindows();
        return new("Запускать вместе с Windows", current.StartWithWindows && !blocked, () =>
        {
            if (current.StartWithWindows && blocked)
                Autostart.Unblock();
            else
                settings.Update(s => s with { StartWithWindows = !s.StartWithWindows });
        }, Note: blocked && current.StartWithWindows ? "Выключено в диспетчере задач Windows" : "Программа стартует в трее");
    }

    private Entry Toggle(string text, bool isChecked, Func<AppSettings, AppSettings> change) =>
        new(text, isChecked, () => settings.Update(change));

    private Entry Group<T>(string text, T current, Func<AppSettings, T, AppSettings> set, params (T Value, string Text)[] options)
        where T : struct, Enum =>
        new(text, Choice: true, Children: options
            .Select(o => new Entry(o.Text, EqualityComparer<T>.Default.Equals(current, o.Value), () => settings.Update(s => set(s, o.Value))))
            .ToList());

    // Готовые числа для меню по правому щелчку: отмечен вариант, совпавший с числом (с ползунка число может быть между ними).
    private Entry Presets(string text, double current, Func<AppSettings, double, AppSettings> set, params (double Value, string Text)[] options) =>
        new(text, Choice: true, Children: options
            .Select(o => new Entry(o.Text, Math.Abs(current - o.Value) < 0.5, () => settings.Update(s => set(s, o.Value))))
            .ToList());

    private Entry Slider(string text, double min, double max, double value, double step, Func<double, string> format,
        Func<AppSettings, double, AppSettings> set) =>
        new(text, Slider: new SettingsSlider(min, max, value, step, format, v => settings.Update(s => set(s, Math.Round(v, 2)))));

    internal static string HeaderName(Entry entry) => entry.Note is null ? entry.Text : $"{entry.Text}, {entry.Note}";

    private static object ToWpf(Entry entry)
    {
        if (entry.IsSeparator)
            return new Separator { Style = (Style)Application.Current.FindResource("DarkSeparator") };
        var item = new MenuItem
        {
            Header = entry.Note is null ? entry.Text : TwoLines(entry.Text, entry.Note),
            Style = (Style)Application.Current.FindResource("DarkMenuItem"),
            IsChecked = entry.Checked == true,
            IsEnabled = entry.Enabled,
        };
        // Заголовок из двух строк — не текст: без имени экранный диктор молчал бы.
        System.Windows.Automation.AutomationProperties.SetName(item, HeaderName(entry));
        if (entry.Click is { } click)
            item.Click += (_, _) => click();
        if (entry.Preview is { } preview)
            HoverPreview.Attach(item, preview, PlacementMode.Right);
        foreach (var child in entry.Children ?? [])
            item.Items.Add(ToWpf(child));
        return item;
    }

    // Песня в меню трея: название и под ним исполнитель, а не одна строка через тире.
    private static StackPanel TwoLines(string title, string note)
    {
        const double maxWidth = 280;
        var first = new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = maxWidth, HorizontalAlignment = HorizontalAlignment.Left };
        first.SetResourceReference(TextBlock.ForegroundProperty, "MenuText");
        var second = new TextBlock { Text = note, FontSize = UiScale.Small, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = maxWidth, HorizontalAlignment = HorizontalAlignment.Left };
        second.SetResourceReference(TextBlock.ForegroundProperty, "MenuTextSubtle");
        return new StackPanel { Children = { first, second } };
    }
}

/// <summary>Пункт настроек. С <c>Choice</c> — выбор одного из вариантов; с <c>Checked</c> — переключатель; иначе действие.</summary>
/// <c>Look</c> — как вкладка показывает выбор; <c>Verb</c> — надпись на кнопке действия; <c>Status</c> — что сейчас, рядом с выбором; <c>Note</c> — пояснение под пунктом;
/// <c>Busy</c> — сочетание клавиш заняла другая программа; <c>Number</c> — поле числа.
public sealed record SettingsEntry(string Text, bool? Checked = null, Action? Click = null, IReadOnlyList<SettingsEntry>? Children = null,
    bool Enabled = true, bool Choice = false, Func<FrameworkElement?>? Preview = null,
    string? Value = null, Action<string>? Capture = null,
    IReadOnlyList<Rgb>? Swatch = null, Rgb? Color = null, Action<Rgb>? PickColor = null, SettingsSlider? Slider = null,
    ChoiceLook Look = ChoiceLook.Auto, string? Verb = null, string? Status = null, string? Note = null, bool Busy = false, SettingsNumber? Number = null,
    bool Stripes = false, bool Plus = false)
{
    /// <summary>Пункт-сочетание клавиш: <c>Value</c> — текущее («» — нет), <c>Capture</c> — записать новое.</summary>
    public bool IsHotkey => Capture is not null;

    public static readonly SettingsEntry Separator = new("-");
    public bool IsSeparator => Text == "-";
}

/// <summary>
/// Раздел вкладки: рисунок-редактор над пунктами, пункты и, если раздел составной, его части — каждая своей карточкой.
/// <c>Icon</c> — ключ значка из Icons.xaml для списка разделов и заголовка.
/// </summary>
public sealed record SettingsSection(string Title, IReadOnlyList<SettingsEntry> Entries, Func<FrameworkElement>? Editor = null,
    IReadOnlyList<SettingsSection>? Parts = null, string? Icon = null)
{
    /// <summary>Пункты раздела вместе с пунктами его частей.</summary>
    public IEnumerable<SettingsEntry> AllEntries => Entries.Concat((Parts ?? []).SelectMany(p => p.AllEntries));
}

/// <summary>Ползунок во вкладке: границы, шаг, текст значения и запись выбранного (когда ползунок отпустили).</summary>
public sealed record SettingsSlider(double Min, double Max, double Value, double Step, Func<double, string> Format, Action<double> Set);

/// <summary>Поле целого числа с подписью единиц («мин», «песен»); записывается по Enter или когда поле отпустили.</summary>
public sealed record SettingsNumber(int Min, int Max, int Value, string Unit, Action<int> Set);

/// <summary>
/// Как вкладка показывает выбор одного из вариантов. Auto: образцы цвета, если у всех вариантов есть образец, иначе сегменты.
/// В меню по правому щелчку выбор всегда подменю с галочкой.
/// </summary>
public enum ChoiceLook
{
    Auto,
    Dropdown,
    Cards,
}

/// <summary>Таймер сна для меню: сам таймер и песня, которая играет сейчас.</summary>
public sealed record SleepControl(SleepTimer Timer, Func<string> VideoId);

/// <summary>Пункт верхней части меню трея; текст «-» — разделитель.</summary>
public sealed record TrayItem(string Text, Action? Click = null, bool Enabled = true, string? Note = null);
