using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Вкладка настроек в окне программы: разделы слева со значками, справа их пункты. Пункты те же, что в меню
/// (<see cref="SettingsMenu"/>), поэтому настройка не может оказаться только в одном месте. Составной раздел показывает
/// части отдельными карточками, а сверху — кнопки перехода к ним. Страница строится заново после каждого изменения.
/// </summary>
public sealed class SettingsView : UserControl
{
    private const double NavWidth = 232;
    private const double ContentMaxWidth = 720;
    private const double ContentMinWidth = 320;
    private const double ScrollBarGap = 12;
    private const double CardPadding = 20;

    private SettingsMenu? _menu;
    private readonly StackPanel _nav = new() { Margin = new Thickness(12, 4, 12, 12) };
    private readonly StackPanel _content = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ScrollViewer _scroll;
    private string? _section;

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
        // Карточки во всю ширину, но не шире 720: на большом окне длинные строки читать неудобно.
        _scroll.SizeChanged += (_, e) => _content.Width = ContentWidth(e.NewSize.Width);
        var back = new Button { Content = "← К музыке", Style = (Style)FindResource("SettingsBack") };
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
        grid.Children.Add(left);
        grid.Children.Add(_scroll);
        Content = grid;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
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
                    new TextBlock { Text = "YTM Bar", FontSize = 15, FontWeight = FontWeights.SemiBold },
                    new TextBlock { Text = "Настройки", FontSize = 12, Foreground = (Brush)FindResource("MenuTextSubtle") },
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
        settings.Changed += (_, _) => Dispatcher.BeginInvoke(Refresh);
    }

    /// <summary>Перестроить страницу, сохранив раздел и место прокрутки.</summary>
    public void Refresh()
    {
        if (_menu is null || !IsVisible)
            return;
        var offset = _scroll.VerticalOffset;
        var sections = _menu.Sections();
        var current = sections.FirstOrDefault(s => s.Title == _section) ?? sections[0];
        _section = current.Title;
        _nav.Children.Clear();
        foreach (var section in sections)
            _nav.Children.Add(NavItem(section));
        _content.Children.Clear();
        _content.Children.Add(Title(current));
        AddSection(_content, current, "MenuSurface");
        if (current.Parts is { Count: > 0 } parts)
            AddParts(parts);
        if (current.Title == _menu.AboutSectionTitle)
            _content.Children.Add(Hint(StartupInfo.Describe([])));
        _scroll.ScrollToVerticalOffset(offset);
    }

    private ToggleButton NavItem(SettingsSection section)
    {
        var title = section.Title;
        var selected = title == _section;
        var item = new ToggleButton
        {
            Content = Labeled(section.Icon, title, 18, selected ? "MenuAccent" : "MenuTextSubtle", 14),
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
            new TextBlock { Text = section.Title, FontSize = 26, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 2) },
        },
    };

    // Части раздела: сверху кнопки перехода, ниже каждая часть своей карточкой с заголовком и значком.
    private void AddParts(IReadOnlyList<SettingsSection> parts)
    {
        var jumps = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        _content.Children.Add(jumps);
        foreach (var part in parts)
        {
            var body = new StackPanel();
            body.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 16),
                Children =
                {
                    Badge(part.Icon, 32, 18),
                    new TextBlock { Text = part.Title, FontSize = 18, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 1) },
                },
            });
            AddSection(body, part, "SettingsInner");
            var card = new Border
            {
                Background = (Brush)FindResource("SettingsCard"),
                BorderBrush = (Brush)FindResource("SettingsCardEdge"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(CardPadding, 18, CardPadding, 8),
                Margin = new Thickness(0, 0, 0, 18),
                Child = body,
            };
            _content.Children.Add(card);
            var jump = new Button { Content = Labeled(part.Icon, part.Title, 16, "MenuAccent", 13), Style = (Style)FindResource("SettingsJump") };
            System.Windows.Automation.AutomationProperties.SetName(jump, part.Title);
            jump.Click += (_, _) => _scroll.ScrollToVerticalOffset(card.TranslatePoint(new Point(0, 0), _content).Y);
            jumps.Children.Add(jump);
        }
    }

    private void AddSection(Panel target, SettingsSection section, string cardBrush)
    {
        if (section.Editor is { } editor)
            target.Children.Add(editor());
        AddEntries(target, section.Entries, cardBrush);
    }

    // Подряд идущие пункты собираются в одну карточку; вложенная группа пунктов начинает свою, с заголовком.
    private void AddEntries(Panel target, IEnumerable<SettingsEntry> entries, string cardBrush)
    {
        StackPanel? card = null;
        foreach (var entry in entries)
        {
            if (entry.IsSeparator)
            {
                card = null;
                continue;
            }
            if (entry.Children is { } children && !entry.Choice)
            {
                target.Children.Add(new TextBlock
                {
                    Text = entry.Text,
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource("MenuTextSubtle"),
                    Margin = new Thickness(2, 12, 0, 8),
                });
                card = null;
                AddEntries(target, children, cardBrush);
                card = null;
                continue;
            }
            if (card is null)
            {
                card = new StackPanel();
                target.Children.Add(new Border
                {
                    Background = (Brush)FindResource(cardBrush),
                    BorderBrush = (Brush)FindResource("MenuEdge"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Margin = new Thickness(0, 0, 0, 12),
                    Child = card,
                });
            }
            if (card.Children.Count > 0)
                card.Children.Add(new Border { Height = 1, Background = (Brush)FindResource("MenuEdge"), Margin = new Thickness(16, 0, 16, 0) });
            card.Children.Add(Row(entry));
        }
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

    private FrameworkElement Row(SettingsEntry entry)
    {
        if (entry is { Choice: true, Children: { } options })
        {
            var panel = new StackPanel { Margin = new Thickness(16, 12, 16, 10) };
            panel.Children.Add(new TextBlock { Text = entry.Text, FontSize = 14, Margin = new Thickness(0, 0, 0, 8) });
            var wrap = new WrapPanel();
            foreach (var option in options)
                wrap.Children.Add(Pill(option));
            panel.Children.Add(wrap);
            return panel;
        }
        var grid = new Grid { Margin = new Thickness(16, 11, 16, 11), MinHeight = 28 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(new TextBlock { Text = entry.Text, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        FrameworkElement control = entry.Checked is { } isChecked ? Switch(entry, isChecked) : Action(entry);
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);
        return grid;
    }

    private ToggleButton Pill(SettingsEntry option)
    {
        var pill = new ToggleButton { Content = option.Text, IsChecked = option.Checked == true, Style = (Style)FindResource("SettingsPill") };
        OnToggled(pill, () => Invoke(option));
        if (option.Preview is { } preview)
            HoverPreview.Attach(pill, preview, PlacementMode.Top);
        return pill;
    }

    private ToggleButton Switch(SettingsEntry entry, bool isChecked)
    {
        var toggle = new ToggleButton { IsChecked = isChecked, Style = (Style)FindResource("SettingsSwitch"), IsEnabled = entry.Enabled };
        System.Windows.Automation.AutomationProperties.SetName(toggle, entry.Text);
        OnToggled(toggle, () => Invoke(entry));
        return toggle;
    }

    private Button Action(SettingsEntry entry)
    {
        var button = new Button { Content = "Открыть", Style = (Style)FindResource("DarkButton"), IsEnabled = entry.Enabled };
        System.Windows.Automation.AutomationProperties.SetName(button, entry.Text);
        button.Click += (_, _) => Invoke(entry);
        return button;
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
        FontSize = 12.5,
        Foreground = (Brush)FindResource("MenuTextSubtle"),
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(2, 4, 0, 0),
    };
}
