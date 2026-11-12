using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using YtmBar.Core;
using Forms = System.Windows.Forms;

namespace YtmBar.Shell;

/// <summary>
/// Вкладка настроек в окне программы: разделы слева со значками, справа их пункты. Пункты те же, что в меню
/// (<see cref="SettingsMenu"/>), поэтому настройка не может оказаться только в одном месте. Составной раздел показывает
/// части отдельными карточками, а сверху — кнопки перехода к ним. Страница строится заново после каждого изменения.
/// </summary>
public sealed class SettingsView : UserControl
{
    private const double NavWidth = 232;
    // Шире 720: рисунки мест (окно программы особенно) были мелкими, справа пустовало (владелец, 09.11.2026).
    private const double ContentMaxWidth = 1160;
    private const double ContentMinWidth = 320;
    private const double ScrollBarGap = 12;
    private const double CardPadding = 20;

    private SettingsMenu? _menu;
    private readonly StackPanel _nav = new() { Margin = new Thickness(12, 4, 12, 12) };
    private readonly StackPanel _content = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly ScrollViewer _scroll;
    private string? _section;
    private string? _part;
    private bool _capturing;

    /// <summary>Кнопка «К музыке» или Esc.</summary>
    public event EventHandler? CloseRequested;

    public SettingsView()
    {
        Focusable = true;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        Foreground = (Brush)FindResource("MenuText");
        Background = (Brush)FindResource("SettingsPage");
        _scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(36, 28, 36, 36),
            Content = _content,
        };
        _scroll.Resources[typeof(ScrollBar)] = FindResource("SettingsScrollBar");
        // Карточки во всю ширину, но не шире ContentMaxWidth, страница по центру.
        _scroll.SizeChanged += (_, e) => _content.Width = ContentWidth(e.NewSize.Width);
        // «Вернуться» с нотой, а не стрелкой (просьба владельца 12.11.2026).
        var back = new Button { Content = Labeled("Icon.MusicNote", "Вернуться", 16, "MenuAccent", UiScale.Body), Style = (Style)FindResource("SettingsBack") };
        System.Windows.Automation.AutomationProperties.SetName(back, "Вернуться");
        back.Click += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
        var left = new DockPanel { Background = (Brush)FindResource("SettingsSide") };
        var header = new StackPanel { Margin = new Thickness(12, 16, 12, 10) };
        header.Children.Add(AppHeader());
        header.Children.Add(back);
        DockPanel.SetDock(header, Dock.Top);
        left.Children.Add(header);
        left.Children.Add(_nav);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(NavWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(_scroll, 1);
        // Звёздное небо под всей вкладкой; список разделов полупрозрачный, сквозь него небо чуть видно.
        var backdrop = new SettingsBackdrop();
        Grid.SetColumnSpan(backdrop, 2);
        grid.Children.Add(backdrop);
        grid.Children.Add(left);
        grid.Children.Add(_scroll);
        Content = grid;
        PreviewKeyDown += (_, e) =>
        {
            // Пока ловится сочетание клавиш, Esc отменяет его, а не закрывает вкладку.
            if (e.Key == Key.Escape && !_capturing)
                CloseRequested?.Invoke(this, EventArgs.Empty);
        };
    }

    // Значок программы и название над списком разделов.
    private StackPanel AppHeader() => new()
    {
        Orientation = Orientation.Horizontal,
        Margin = new Thickness(12, 0, 0, 14),
        Children =
        {
            new Image { Source = AppIcon.Image(), Width = 28, Height = 28, VerticalAlignment = VerticalAlignment.Center },
            new StackPanel
            {
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = "YTM Bar", FontSize = UiScale.Body, FontWeight = FontWeights.SemiBold },
                    new TextBlock { Text = "Настройки", FontSize = UiScale.Small, Foreground = (Brush)FindResource("MenuTextSubtle") },
                },
            },
        },
    };

    // ViewportWidth к этому моменту ещё не пересчитан и бывает нулевым: с ним вкладка оказывалась пустой (01.11.2026).
    private double ContentWidth(double scrollWidth) =>
        Math.Clamp(scrollWidth - _scroll.Padding.Left - _scroll.Padding.Right - ScrollBarGap, ContentMinWidth, ContentMaxWidth);

    public void Attach(SettingsMenu menu, SettingsService settings)
    {
        _menu = menu;
        menu.Confirm = text => MessageBox.Show(Window.GetWindow(this)!, text, "YTM Bar", MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No) == MessageBoxResult.Yes;
        settings.Changed += (_, _) => Dispatcher.BeginInvoke(Refresh);
    }

    /// <summary>Перестроить страницу, сохранив раздел и место прокрутки.</summary>
    public void Refresh()
    {
        if (_menu is null || !IsVisible)
            return;
        EndCapture();
        var offset = _scroll.VerticalOffset;
        var sections = _menu.Sections();
        var current = sections.FirstOrDefault(s => s.Title == _section) ?? sections[0];
        _section = current.Title;
        _nav.Children.Clear();
        foreach (var section in sections)
            _nav.Children.Add(NavItem(section));
        _nav.Children.Add(new Border { Height = 1, Background = (Brush)FindResource("SettingsCardRim"), Margin = new Thickness(12, 10, 12, 10) });
        _nav.Children.Add(RepoLink());
        _content.Children.Clear();
        _content.Children.Add(Title(current));
        AddSection(_content, current, "SettingsCard");
        if (current.Parts is { Count: > 0 } parts)
            AddParts(parts);
        if (current.Title == _menu.AboutSectionTitle)
            _content.Children.Add(Hint(StartupInfo.Describe([])));
        _scroll.ScrollToVerticalOffset(offset);
    }

    // Ссылка на репозиторий под разделами, через черту от «Программы» (просьба владельца 12.11.2026).
    private Button RepoLink()
    {
        var link = new Button
        {
            Content = Labeled("Icon.OpenInNew", "GitHub", 18, "MenuTextSubtle", UiScale.Body),
            Style = (Style)FindResource("SettingsBack"),
            ToolTip = SettingsMenu.RepoUrl,
        };
        System.Windows.Automation.AutomationProperties.SetName(link, "GitHub");
        link.Click += (_, _) =>
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(SettingsMenu.RepoUrl) { UseShellExecute = true });
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Log.Warn($"Ссылка на GitHub не открылась: {ex.Message}");
            }
        };
        return link;
    }

    private ToggleButton NavItem(SettingsSection section)
    {
        var title = section.Title;
        var selected = title == _section;
        var item = new ToggleButton
        {
            Content = Labeled(section.Icon, title, 18, selected ? "MenuAccent" : "MenuTextSubtle", UiScale.Body),
            IsChecked = selected,
            Style = (Style)FindResource("SettingsNav"),
        };
        System.Windows.Automation.AutomationProperties.SetName(item, title);
        OnToggled(item, () =>
        {
            _section = title;
            Refresh();
            _scroll.ScrollToTop();
        });
        return item;
    }

    private StackPanel Title(SettingsSection section) => new()
    {
        Orientation = Orientation.Horizontal,
        Margin = new Thickness(0, 0, 0, 20),
        Children =
        {
            Badge(section.Icon, 36, 20),
            new TextBlock { Text = section.Title, FontSize = UiScale.Display, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 2) },
        },
    };

    // Части раздела — вкладки: видна одна часть, без длинной страницы с переходами (просьба владельца 09.11.2026).
    private void AddParts(IReadOnlyList<SettingsSection> parts)
    {
        var current = parts.FirstOrDefault(p => p.Title == _part) ?? parts[0];
        _part = current.Title;
        var tabs = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var part in parts)
        {
            var title = part.Title;
            var selected = title == _part;
            var tab = new ToggleButton
            {
                Content = Labeled(part.Icon, title, 16, selected ? "MenuAccent" : "MenuTextSubtle", UiScale.Body),
                IsChecked = selected,
                Style = (Style)FindResource("SettingsTab"),
            };
            System.Windows.Automation.AutomationProperties.SetName(tab, title);
            OnToggled(tab, () =>
            {
                _part = title;
                Refresh();
                _scroll.ScrollToTop();
            });
            tabs.Children.Add(tab);
        }
        // Черта под вкладками во всю ширину: вкладки читаются как одна полоса.
        _content.Children.Add(new Border
        {
            BorderBrush = (Brush)FindResource("SettingsCardRim"),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Margin = new Thickness(0, -6, 0, 16),
            Child = tabs,
        });
        var body = new StackPanel();
        AddSection(body, current, "SettingsInner");
        _content.Children.Add(new Border
        {
            Background = (Brush)FindResource("SettingsCardFill"),
            BorderBrush = (Brush)FindResource("SettingsCardRim"),
            BorderThickness = new Thickness(1),
            CornerRadius = UiScale.Card,
            Padding = new Thickness(CardPadding, 18, CardPadding, 8),
            Margin = new Thickness(0, 0, 0, 18),
            Child = body,
        });
    }

    private void AddSection(Panel target, SettingsSection section, string cardBrush)
    {
        if (section.Editor is { } editor)
            target.Children.Add(editor());
        AddEntries(target, section.Entries, cardBrush);
    }

    // Пункты раздела карточками в две колонки (CardGrid): группа — своя карточка с заголовком, пункты вне групп — карточка без него.
    // Внутри карточки пункты идут плитками друг за другом, а не строкой во всю ширину (просьба владельца 09.11.2026).
    private void AddEntries(Panel target, IEnumerable<SettingsEntry> entries, string cardBrush)
    {
        var blocks = new List<(string? Title, List<SettingsEntry> Items, bool Wide)>();
        List<SettingsEntry>? loose = null;
        foreach (var entry in entries)
        {
            if (entry.IsSeparator)
            {
                loose = null;
                continue;
            }
            if (entry.Children is { } children && !entry.Choice)
            {
                loose = null;
                blocks.Add((entry.Text, Flatten(children).ToList(), entry.Wide));
                continue;
            }
            if (loose is null)
            {
                loose = [];
                blocks.Add((null, loose, false));
            }
            loose.Add(entry);
        }
        if (blocks.Count == 0)
            return;
        var tiles = blocks.Select(b => Tiles(b.Items)).ToList();
        // Строки (вкл/выкл, сочетания) карточку не расширяют: им хватает половины ширины.
        var slots = CardGrid.Place(blocks.Select((b, i) => b.Wide || tiles[i].Count(t => !IsRow(t)) > NarrowCardTiles).ToList());
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var row = 0; row <= slots.Max(s => s.Row); row++)
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var i = 0; i < blocks.Count; i++)
        {
            var card = Card(blocks[i].Title, tiles[i], cardBrush);
            var slot = slots[i];
            card.Margin = new Thickness(slot.Column == 1 ? CardGap / 2 : 0, 0, slot.Column == 0 && slot.Span == 1 ? CardGap / 2 : 0, CardGap);
            Grid.SetRow(card, slot.Row);
            Grid.SetColumn(card, slot.Column);
            Grid.SetColumnSpan(card, slot.Span);
            grid.Children.Add(card);
        }
        target.Children.Add(grid);
    }

    private const int NarrowCardTiles = 2;
    private const double CardGap = 12;

    private static IEnumerable<SettingsEntry> Flatten(IEnumerable<SettingsEntry> entries) =>
        entries.Where(e => !e.IsSeparator).SelectMany(e => e.Children is { } c && !e.Choice ? Flatten(c) : [e]);

    // Выбор — подпись и варианты; подряд идущие вкл/выкл — одна плитка отмечаемых кнопок; действия — одна плитка кнопок.
    private List<FrameworkElement> Tiles(IReadOnlyList<SettingsEntry> items)
    {
        var tiles = new List<FrameworkElement>();
        WrapPanel? run = null;
        var runKind = 0;
        foreach (var entry in items)
        {
            if (entry is { Choice: true, Children: { } options })
            {
                run = null;
                tiles.Add(ChoiceTile(entry, options));
                continue;
            }
            if (entry.Number is { } number)
            {
                run = null;
                tiles.Add(Row(entry.Text, entry.Note, NumberBox(entry.Text, number), entry.Enabled));
                continue;
            }
            // Свои цвета подряд — одна плитка: кнопки рядом, на каждой образец и название.
            if (entry is { PickColor: { } pick, Color: { } color })
            {
                if (run is null || runKind != ColorRun)
                {
                    run = new WrapPanel();
                    runKind = ColorRun;
                    tiles.Add(Tile(CustomColorsTitle, run));
                }
                run.Children.Add(ColorButton(entry.Text, color, pick));
                continue;
            }
            if (entry.Slider is { } slider)
            {
                run = null;
                // Ползунок — тоже строкой: подпись слева, ползунок и значение справа, как у переключателей.
                var control = SliderRow(entry.Text, slider);
                control.IsEnabled = entry.Enabled;
                tiles.Add(Row(entry.Text, entry.Note, control, entry.Enabled));
                continue;
            }
            if (entry.IsHotkey)
            {
                run = null;
                tiles.Add(HotkeyRow(entry));
                continue;
            }
            // Вкл/выкл — строка с переключателем справа, как в «Параметрах» Windows 11 (просьба владельца 10.11.2026).
            if (entry.Checked is { } on)
            {
                run = null;
                tiles.Add(SwitchRow(entry, on));
                continue;
            }
            var kind = entry.Checked is null ? 2 : 1;
            if (run is null || runKind != kind)
            {
                run = new WrapPanel();
                runKind = kind;
                tiles.Add(Tile(null, run));
            }
            run.Children.Add(entry.Checked is { } isChecked ? TogglePill(entry, isChecked) : Action(entry));
        }
        return tiles;
    }

    private const int ColorRun = 3;
    private const string CustomColorsTitle = "Свои цвета";

    private StackPanel Tile(string? title, FrameworkElement body)
    {
        var tile = new StackPanel { Margin = new Thickness(0, 0, 28, 10), VerticalAlignment = VerticalAlignment.Top };
        if (title is not null)
            tile.Children.Add(new TextBlock { Text = title, FontSize = UiScale.Small, Foreground = (Brush)FindResource("MenuTextSubtle"), Margin = new Thickness(2, 0, 0, 7) });
        tile.Children.Add(body);
        return tile;
    }

    private Border Card(string? title, IReadOnlyList<FrameworkElement> tiles, string cardBrush)
    {
        var body = new StackPanel();
        if (title is not null)
        {
            body.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = UiScale.Body,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 12),
            });
        }
        // Плитки подряд — одна строка с переносом; строки-пункты — во всю ширину карточки.
        WrapPanel? wrap = null;
        foreach (var tile in tiles)
        {
            if (IsRow(tile))
            {
                wrap = null;
                body.Children.Add(tile);
                continue;
            }
            if (wrap is null)
            {
                wrap = new WrapPanel();
                body.Children.Add(wrap);
            }
            wrap.Children.Add(tile);
        }
        return new Border
        {
            // Один вид карточек на всей вкладке (cardBrush остался для частей «Кнопок и вида» как запасной цвет).
            Background = (Brush)TryFindResource("SettingsCardFill") ?? (Brush)FindResource(cardBrush),
            BorderBrush = (Brush)FindResource("SettingsCardRim"),
            BorderThickness = new Thickness(1),
            CornerRadius = UiScale.Card,
            Padding = new Thickness(18, 16, 6, 8),
            Child = body,
        };
    }
    // Значок в розоватой плашке: заголовок раздела и части.
    private Border Badge(string? icon, double size, double glyph)
    {
        var badge = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size * 0.28),
            Background = (Brush)FindResource("SettingsBadge"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (icon is not null)
            badge.Child = Glyph(icon, glyph, "MenuAccent");
        return badge;
    }

    private StackPanel Labeled(string? icon, string text, double glyph, string glyphBrush, double fontSize)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        if (icon is not null)
            panel.Children.Add(Glyph(icon, glyph, glyphBrush));
        panel.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = fontSize,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(icon is null ? 0 : 10, 0, 0, 0),
        });
        return panel;
    }

    private Viewbox Glyph(string icon, double size, string brush) => new()
    {
        Width = size,
        Height = size,
        VerticalAlignment = VerticalAlignment.Center,
        Child = new Canvas
        {
            Width = 960,
            Height = 960,
            Children = { new Path { Data = (Geometry)FindResource(icon), Fill = (Brush)FindResource(brush) } },
        },
    };

    private const string RowTag = "row";

    private static bool IsRow(FrameworkElement tile) => Equals(tile.Tag, RowTag);

    // Выбор: выпадающий список, карточки с рисунком, образцы цвета (вариант без образца — кнопка «+» после них) или сегменты.
    private FrameworkElement ChoiceTile(SettingsEntry entry, IReadOnlyList<SettingsEntry> options)
    {
        if (entry.Look == ChoiceLook.Dropdown)
            return Row(entry.Text, entry.Note, Dropdown(entry.Text, options), entry.Enabled);
        if (entry.Look == ChoiceLook.Cards)
            return Tile(entry.Text, ChoiceCards(options));
        var withSwatch = options.Where(o => o.Swatch is not null).ToList();
        if (withSwatch.Count > 0 && withSwatch.Count >= options.Count - 1)
        {
            var add = options.FirstOrDefault(o => o.Swatch is null) is { } extra ? AddSwatch(extra) : null;
            // Название выбранного — в строку с заголовком, а не под кружками (просьба владельца 12.11.2026).
            var chosen = options.FirstOrDefault(o => o.Checked == true)?.Text ?? "";
            var tile = Tile(null, Swatches(withSwatch, add));
            tile.Children.Insert(0, new TextBlock
            {
                FontSize = UiScale.Small,
                Margin = new Thickness(2, 0, 0, 7),
                Inlines =
                {
                    new System.Windows.Documents.Run(entry.Text) { Foreground = (Brush)FindResource("MenuTextSubtle") },
                    new System.Windows.Documents.Run("   " + chosen) { Foreground = (Brush)FindResource("MenuText") },
                },
            });
            return tile;
        }
        return Tile(entry.Text, Segmented(options));
    }

    // Строка: подпись (и пояснение под ней) слева, управление справа.
    private Border Row(string title, string? note, FrameworkElement control, bool enabled = true)
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        text.Children.Add(new TextBlock { Text = title, FontSize = UiScale.Body, TextWrapping = TextWrapping.Wrap, Opacity = enabled ? 1 : 0.5 });
        if (note is not null)
            text.Children.Add(new TextBlock { Text = note, FontSize = UiScale.Small, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("MenuTextSubtle"), Margin = new Thickness(0, 2, 0, 0) });
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, 1);
        grid.Children.Add(text);
        grid.Children.Add(control);
        return new Border { Style = (Style)FindResource("SettingsRow"), Child = grid, Tag = RowTag };
    }

    // Строка вкл/выкл: щелчок по всей строке тоже переключает.
    private Border SwitchRow(SettingsEntry entry, bool isChecked)
    {
        var toggle = new ToggleButton { IsChecked = isChecked, Style = (Style)FindResource("SettingsSwitch"), IsEnabled = entry.Enabled };
        System.Windows.Automation.AutomationProperties.SetName(toggle, entry.Text);
        OnToggled(toggle, () => Invoke(entry));
        var row = Row(entry.Text, entry.Note, toggle, entry.Enabled);
        row.Cursor = entry.Enabled ? Cursors.Hand : null;
        row.MouseLeftButtonUp += (_, e) =>
        {
            if (entry.Enabled && e.OriginalSource is DependencyObject source && !IsInside(source, toggle))
                toggle.IsChecked = !toggle.IsChecked;
        };
        return row;
    }

    private static bool IsInside(DependencyObject node, DependencyObject parent)
    {
        for (var current = node; current is not null; current = VisualTreeHelper.GetParent(current) ?? LogicalTreeHelper.GetParent(current))
        {
            if (current == parent)
                return true;
        }
        return false;
    }

    private ComboBox Dropdown(string title, IReadOnlyList<SettingsEntry> options)
    {
        var combo = new ComboBox { Style = (Style)FindResource("SettingsCombo") };
        System.Windows.Automation.AutomationProperties.SetName(combo, title);
        foreach (var option in options)
            combo.Items.Add(new ComboBoxItem { Content = option.Text, IsEnabled = option.Enabled });
        combo.SelectedIndex = options.ToList().FindIndex(o => o.Checked == true);
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex >= 0)
                Invoke(options[combo.SelectedIndex]);
        };
        return combo;
    }

    // Карточки с рисунком варианта (Preview) и названием под ним: тема блоков.
    private WrapPanel ChoiceCards(IReadOnlyList<SettingsEntry> options)
    {
        var row = new WrapPanel();
        foreach (var option in options)
        {
            var body = new StackPanel();
            if (option.Preview?.Invoke() is { } picture)
                body.Children.Add(new Border { Child = picture, Margin = new Thickness(0, 0, 0, 10), HorizontalAlignment = HorizontalAlignment.Center });
            body.Children.Add(new TextBlock { Text = option.Text, FontSize = UiScale.Body, HorizontalAlignment = HorizontalAlignment.Center });
            if (option.Note is not null)
                body.Children.Add(new TextBlock { Text = option.Note, FontSize = UiScale.Small, Foreground = (Brush)FindResource("MenuTextSubtle"), HorizontalAlignment = HorizontalAlignment.Center });
            var card = new ToggleButton { Content = body, IsChecked = option.Checked == true, Style = (Style)FindResource("SettingsChoiceCard"), MinWidth = 200 };
            System.Windows.Automation.AutomationProperties.SetName(card, option.Text);
            OnToggled(card, () => Invoke(option));
            row.Children.Add(card);
        }
        return row;
    }

    // «+» после образцов: свой вариант (визуализатор — окно своих цветов).
    private Button AddSwatch(SettingsEntry entry)
    {
        var button = new Button
        {
            Style = (Style)FindResource("SettingsClear"),
            Width = 38,
            Height = 38,
            Margin = new Thickness(0, 0, 6, 6),
            ToolTip = entry.Text,
            Content = null,
        };
        button.Template = AddTemplate();
        System.Windows.Automation.AutomationProperties.SetName(button, entry.Text);
        button.Click += (_, _) => Invoke(entry);
        return button;
    }

    private static ControlTemplate AddTemplate()
    {
        var ring = new FrameworkElementFactory(typeof(Ellipse));
        ring.SetValue(Shape.StrokeProperty, new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)));
        ring.SetValue(Shape.StrokeThicknessProperty, 1.5);
        ring.SetValue(Shape.StrokeDashArrayProperty, new DoubleCollection([3, 2]));
        ring.SetValue(FrameworkElement.MarginProperty, new Thickness(5));
        var plus = new FrameworkElementFactory(typeof(Path));
        plus.SetValue(Path.DataProperty, Geometry.Parse("M0,6 L12,6 M6,0 L6,12"));
        plus.SetValue(Shape.StrokeProperty, new SolidColorBrush(Color.FromRgb(0xDD, 0xDD, 0xDD)));
        plus.SetValue(Shape.StrokeThicknessProperty, 1.6);
        plus.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        plus.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        var grid = new FrameworkElementFactory(typeof(Grid));
        grid.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
        grid.AppendChild(ring);
        grid.AppendChild(plus);
        return new ControlTemplate(typeof(Button)) { VisualTree = grid };
    }

    // Образец палитры полос: полоски её цветов по кругу.
    private static Grid StripesDrawing(IReadOnlyList<Rgb> colors)
    {
        var stops = new GradientStopCollection();
        for (var i = 0; i < colors.Count; i++)
        {
            stops.Add(new GradientStop(Wpf(colors[i]), (double)i / colors.Count));
            stops.Add(new GradientStop(Wpf(colors[i]), (double)(i + 1) / colors.Count));
        }
        return new Grid
        {
            Width = 28,
            Height = 28,
            Children =
            {
                new Ellipse { Fill = new LinearGradientBrush(stops, new Point(0, 0), new Point(1, 0)) },
                new Ellipse { Stroke = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), StrokeThickness = 1 },
            },
        };
    }

    // Целое число с единицами; запись — по Enter или когда поле отпустили, неверное число возвращает прежнее.
    private StackPanel NumberBox(string title, SettingsNumber spec)
    {
        var box = new TextBox { Text = spec.Value.ToString(), Style = (Style)FindResource("SettingsNumber"), MaxLength = 4 };
        System.Windows.Automation.AutomationProperties.SetName(box, title);
        box.PreviewTextInput += (_, e) => e.Handled = !e.Text.All(char.IsDigit);
        void Commit()
        {
            if (int.TryParse(box.Text, out var value) && value != spec.Value)
                spec.Set(Math.Clamp(value, spec.Min, spec.Max));
            else
                box.Text = spec.Value.ToString();
        }
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
                Commit();
        };
        box.LostKeyboardFocus += (_, _) => Commit();
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                box,
                new TextBlock { Text = spec.Unit, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), Foreground = (Brush)FindResource("MenuTextSubtle") },
            },
        };
    }

    // Сочетание клавиш строкой: действие слева; справа «занято» (если так), клавиша и крестик «убрать».
    private Border HotkeyRow(SettingsEntry entry)
    {
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        if (entry.Busy)
        {
            right.Children.Add(new TextBlock
            {
                Text = "занято другой программой",
                FontSize = UiScale.Small,
                Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0x9A, 0x6A)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0),
            });
        }
        right.Children.Add(HotkeyButton(entry));
        var clear = new Button
        {
            Style = (Style)FindResource("SettingsClear"),
            IsEnabled = entry.Enabled && !string.IsNullOrEmpty(entry.Value),
            ToolTip = "Убрать сочетание",
        };
        System.Windows.Automation.AutomationProperties.SetName(clear, "Убрать: " + entry.Text);
        clear.Click += (_, _) => Capture(entry, "");
        right.Children.Add(clear);
        return Row(entry.Text, entry.Note, right, entry.Enabled);
    }

    // Выбор одного варианта — сегменты на общей тёмной дорожке, выбранный залит фиолетовым (просьба владельца 09.11.2026:
    // серые «таблетки» выглядели скучно).
    private Border Segmented(IReadOnlyList<SettingsEntry> options)
    {
        var row = new WrapPanel();
        foreach (var option in options)
        {
            var segment = new ToggleButton { Content = option.Text, IsChecked = option.Checked == true, Style = (Style)FindResource("SettingsSegment") };
            OnToggled(segment, () => Invoke(option));
            if (option.Preview is { } preview)
                HoverPreview.Attach(segment, preview, PlacementMode.Top);
            row.Children.Add(segment);
        }
        return new Border
        {
            Background = (Brush)FindResource("SegmentTrack"),
            BorderBrush = (Brush)FindResource("SegmentTrackEdge"),
            BorderThickness = new Thickness(1),
            CornerRadius = UiScale.Card,
            Padding = new Thickness(3),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = row,
        };
    }

    // Выбор цвета — круглые образцы с названием в подсказке (лава: шарик воска на воде, сверху фон); название выбранного — под ними.
    private StackPanel Swatches(IReadOnlyList<SettingsEntry> options, Button? add = null)
    {
        var row = new WrapPanel();
        foreach (var option in options)
        {
            var swatch = new ToggleButton
            {
                IsChecked = option.Checked == true,
                Style = (Style)FindResource("SettingsSwatch"),
                ToolTip = option.Text,
                Content = option.Stripes ? StripesDrawing(option.Swatch!) : option.Plus ? WithPlus(SwatchDrawing(option.Swatch!)) : SwatchDrawing(option.Swatch!),
            };
            System.Windows.Automation.AutomationProperties.SetName(swatch, option.Text);
            OnToggled(swatch, () => Invoke(option));
            row.Children.Add(swatch);
        }
        if (add is not null)
            row.Children.Add(add);
        return new StackPanel { Children = { row } };
    }

    // Свой вариант среди готовых: на образце «+», чтобы его было видно (владелец не нашёл свои цвета лавы, 12.11.2026).
    private static Grid WithPlus(Grid swatch)
    {
        swatch.Children.Add(new Ellipse { Width = 14, Height = 14, Fill = new SolidColorBrush(Color.FromArgb(0xE0, 0x12, 0x12, 0x18)), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom });
        swatch.Children.Add(new Path
        {
            Data = Geometry.Parse("M0,4 L8,4 M4,0 L4,8"),
            Stroke = Brushes.White,
            StrokeThickness = 1.4,
            Width = 14,
            Height = 14,
            Margin = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            RenderTransform = new TranslateTransform(3, 3),
        });
        return swatch;
    }

    // Первый цвет — шарик внизу, второй — вода, третий — фон сверху.
    private static Grid SwatchDrawing(IReadOnlyList<Rgb> colors)
    {
        Brush Paint(int i) => new SolidColorBrush(Wpf(colors[Math.Min(i, colors.Count - 1)]));
        var water = new LinearGradientBrush(
            [new GradientStop(Wpf(colors[Math.Min(2, colors.Count - 1)]), 0), new GradientStop(Wpf(colors[Math.Min(1, colors.Count - 1)]), 0.75)],
            new Point(0, 0), new Point(0, 1));
        return new Grid
        {
            Width = 28,
            Height = 28,
            Children =
            {
                new Ellipse { Fill = water },
                new Ellipse { Fill = Paint(0), Width = 13, Height = 11, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 3) },
                new Ellipse { Stroke = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), StrokeThickness = 1 },
            },
        };
    }

    // Свой цвет: образец и код цвета; щелчок открывает выбор цвета Windows.
    private Button ColorButton(string title, Rgb color, Action<Rgb> pick)
    {
        var button = new Button
        {
            Style = (Style)FindResource("DarkButton"),
            Margin = new Thickness(0, 0, 6, 6),
            ToolTip = $"#{color.ToHex()}, выбрать цвет",
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new Ellipse
                    {
                        Width = 16,
                        Height = 16,
                        Fill = new SolidColorBrush(Wpf(color)),
                        Stroke = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
                        Margin = new Thickness(0, 0, 8, 0),
                    },
                    new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center },
                },
            },
        };
        System.Windows.Automation.AutomationProperties.SetName(button, title);
        button.Click += (_, _) =>
        {
            using var dialog = new Forms.ColorDialog
            {
                FullOpen = true,
                AnyColor = true,
                Color = System.Drawing.Color.FromArgb(color.R, color.G, color.B),
            };
            if (dialog.ShowDialog() != Forms.DialogResult.OK)
                return;
            pick(new Rgb(dialog.Color.R, dialog.Color.G, dialog.Color.B));
            Dispatcher.BeginInvoke(Refresh);
        };
        return button;
    }

    private const double SliderWidth = 200;

    // Ползунок и значение рядом. Значение записывается, когда ползунок отпустили: запись перестраивает вкладку,
    // и ползунок под мышью пропал бы посреди движения.
    private StackPanel SliderRow(string title, SettingsSlider spec)
    {
        var value = new TextBlock
        {
            Text = spec.Format(spec.Value),
            MinWidth = 64,
            Margin = new Thickness(12, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var slider = new Slider
        {
            Minimum = spec.Min,
            Maximum = spec.Max,
            Value = spec.Value,
            SmallChange = spec.Step,
            LargeChange = spec.Step * 5,
            TickFrequency = spec.Step,
            IsSnapToTickEnabled = true,
            Focusable = true,
            Width = SliderWidth,
            Style = (Style)FindResource("ThinSlider"),
        };
        System.Windows.Automation.AutomationProperties.SetName(slider, title);
        // Цвета тонкого ползунка берутся из ресурсов места, где он стоит: во вкладке — дорожка и фиолетовая заливка.
        slider.Resources["Track"] = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
        slider.Resources["Fg"] = FindResource("MenuAccent");
        slider.ValueChanged += (_, e) => value.Text = spec.Format(e.NewValue);
        void Commit()
        {
            if (Math.Abs(slider.Value - spec.Value) > spec.Step / 2)
                spec.Set(slider.Value);
        }
        slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => Commit()));
        slider.PreviewMouseLeftButtonUp += (_, _) => Dispatcher.BeginInvoke(Commit);
        slider.KeyUp += (_, _) => Commit();
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { slider, value } };
    }

    private static Color Wpf(Rgb c) => Color.FromRgb(c.R, c.G, c.B);

    // Вкл/выкл — «таблетка» с кружком (SettingsToggleChip): переключатели-ползунки владелец просил убрать.
    private ToggleButton TogglePill(SettingsEntry entry, bool isChecked)
    {
        var toggle = new ToggleButton { Content = entry.Text, IsChecked = isChecked, Style = (Style)FindResource("SettingsToggleChip"), IsEnabled = entry.Enabled };
        System.Windows.Automation.AutomationProperties.SetName(toggle, entry.Text);
        OnToggled(toggle, () => Invoke(entry));
        return toggle;
    }

    private Button Action(SettingsEntry entry)
    {
        var button = new Button { Content = entry.Text, Style = (Style)FindResource("DarkButton"), IsEnabled = entry.Enabled, Margin = new Thickness(0, 0, 6, 6) };
        System.Windows.Automation.AutomationProperties.SetName(button, entry.Text);
        button.Click += (_, _) => Invoke(entry);
        return button;
    }

    private const string HotkeyEmpty = "Не задано";
    private const string HotkeyPrompt = "Нажмите сочетание";
    private const string HotkeyWeak = "Нужен Ctrl, Alt или Win";

    // Сочетание клавиш: щелчок по кнопке, затем само сочетание. Esc — отмена, Backspace или Delete — убрать.
    private Button HotkeyButton(SettingsEntry entry)
    {
        var button = new Button
        {
            Content = string.IsNullOrEmpty(entry.Value) ? HotkeyEmpty : entry.Value,
            Style = (Style)FindResource("SettingsKeycap"),
            IsEnabled = entry.Enabled,
            Opacity = string.IsNullOrEmpty(entry.Value) ? 0.6 : 1,
            ToolTip = "Щёлкните и нажмите новое сочетание. Backspace убирает его, Esc отменяет",
        };
        System.Windows.Automation.AutomationProperties.SetName(button, entry.Text);
        button.Click += (_, _) =>
        {
            _capturing = true;
            _menu?.SuspendHotkeys(true);
            button.Content = HotkeyPrompt;
            button.Focus();
        };
        button.LostKeyboardFocus += (_, _) =>
        {
            if (_capturing)
                Dispatcher.BeginInvoke(Refresh);
        };
        button.PreviewKeyDown += (_, e) =>
        {
            if (!_capturing)
                return;
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape)
            {
                Refresh();
                return;
            }
            if (key is Key.Back or Key.Delete)
            {
                Capture(entry, "");
                return;
            }
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.ImeProcessed)
                return;
            var hotkey = new Hotkey((HotkeyModifiers)(int)Keyboard.Modifiers, KeyInterop.VirtualKeyFromKey(key));
            if (hotkey.IsUsable)
                Capture(entry, hotkey.Format());
            else
                button.Content = HotkeyWeak;
        };
        return button;
    }

    private void Capture(SettingsEntry entry, string value)
    {
        EndCapture();
        entry.Capture?.Invoke(value);
        Dispatcher.BeginInvoke(Refresh);
    }

    private void EndCapture()
    {
        if (!_capturing)
            return;
        _capturing = false;
        _menu?.SuspendHotkeys(false);
    }

    // Не Click: его нет у переключения со стороны (экранный диктор, UI Automation). Страница строится заново после действия,
    // поэтому повторный щелчок по уже выбранному варианту вернёт его отметку. BeginInvoke: кнопку нельзя убирать из её события.
    private void OnToggled(ToggleButton toggle, Action action)
    {
        void Handler(object sender, RoutedEventArgs e) => Dispatcher.BeginInvoke(action);
        toggle.Checked += Handler;
        toggle.Unchecked += Handler;
    }

    // После действия страница строится заново: не каждый пункт сообщает об изменении (автозапуск, запрет Windows).
    private void Invoke(SettingsEntry entry)
    {
        entry.Click?.Invoke();
        Dispatcher.BeginInvoke(Refresh);
    }

    private TextBlock Hint(string text) => new()
    {
        Text = text,
        FontSize = UiScale.Small,
        Foreground = (Brush)FindResource("MenuTextSubtle"),
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(2, 4, 0, 0),
    };
}
