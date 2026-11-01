using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Вкладка настроек в окне программы: разделы слева, справа их пункты. Пункты те же, что в меню (<see cref="SettingsMenu"/>),
/// поэтому настройка не может оказаться только в одном месте. Страница строится заново после каждого изменения.
/// </summary>
public sealed class SettingsView : UserControl
{
    private const double NavWidth = 232;
    private const double ContentMaxWidth = 720;
    private const double ContentMinWidth = 320;
    private const double ScrollBarGap = 12;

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
        var header = new StackPanel { Margin = new Thickness(12, 14, 12, 8) };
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
        {
            var title = section.Title;
            var item = new ToggleButton { Content = title, IsChecked = title == _section, Style = (Style)FindResource("SettingsNav") };
            OnToggled(item, () =>
            {
                _section = title;
                Refresh();
                _scroll.ScrollToTop();
            });
            _nav.Children.Add(item);
        }
        _content.Children.Clear();
        _content.Children.Add(new TextBlock { Text = current.Title, FontSize = 24, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 18) });
        AddEntries(current.Entries);
        if (current.Title == _menu.AboutSectionTitle)
            _content.Children.Add(Hint(StartupInfo.Describe([])));
        _scroll.ScrollToVerticalOffset(offset);
    }

    // Подряд идущие пункты собираются в одну карточку; вложенная группа пунктов начинает свою, с заголовком.
    private void AddEntries(IEnumerable<SettingsEntry> entries)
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
                _content.Children.Add(new TextBlock
                {
                    Text = entry.Text,
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource("MenuTextSubtle"),
                    Margin = new Thickness(2, 12, 0, 8),
                });
                card = null;
                AddEntries(children);
                card = null;
                continue;
            }
            if (card is null)
            {
                card = new StackPanel();
                _content.Children.Add(new Border
                {
                    Background = (Brush)FindResource("MenuSurface"),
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
