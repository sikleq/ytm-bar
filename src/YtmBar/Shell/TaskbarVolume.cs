using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using YtmBar.Core;
using YtmBar.Player;

namespace YtmBar.Shell;

/// <summary>
/// Блок громкости на панели задач рядом с виджетом. Колесо — громкость, правый клик — без звука,
/// левый клик — вертикальный ползунок вверх.
/// </summary>
public sealed class TaskbarVolume : TaskbarChildWindow
{
    public const double WidthDip = 40;
    private const double GlyphDip = 20;

    private readonly Action _togglePopup;
    private readonly Border _block;
    private readonly Path _glyph;
    private PlayerBridge? _player;
    private PlayerState _state = PlayerState.Empty;
    private Brush _blockBrush = Brushes.Transparent;
    private Brush _hoverBrush = Brushes.Transparent;

    public TaskbarVolume(Action togglePopup)
    {
        _togglePopup = togglePopup;
        Title = "YTM Bar Volume Block";
        Width = WidthDip;
        Height = 48;
        _glyph = new Path { Fill = Brushes.White };
        _block = new Border
        {
            Margin = new Thickness(0, 4, 0, 4),
            CornerRadius = new CornerRadius(6),
            Child = new Viewbox
            {
                Width = GlyphDip,
                Height = GlyphDip,
                Child = new Canvas { Width = 960, Height = 960, Children = { _glyph } },
            },
        };
        Content = _block;
        _block.MouseEnter += (_, _) => _block.Background = _hoverBrush;
        _block.MouseLeave += (_, _) => _block.Background = _blockBrush;
        _block.MouseLeftButtonUp += (_, _) => _togglePopup();
        _block.MouseRightButtonUp += async (_, e) =>
        {
            e.Handled = true;
            if (_player is not null)
                await _player.ToggleMuteAsync();
        };
        _block.MouseWheel += async (_, e) => await OnWheel(e);
        Apply(PlayerState.Empty);
    }

    public void Attach(PlayerBridge player)
    {
        _player = player;
        player.StateChanged += (_, s) => Apply(s);
        Apply(player.State);
    }

    public void ApplyLook(Color ink, Brush block, Brush hover)
    {
        _glyph.Fill = new SolidColorBrush(ink);
        _blockBrush = block;
        _hoverBrush = hover;
        _block.Background = _block.IsMouseOver ? hover : block;
    }

    private void Apply(PlayerState state)
    {
        _state = state;
        _glyph.Data = (Geometry)Application.Current.FindResource(VolumePopupWindow.VolumeIcon(state));
        ToolTip = state.Muted ? "Звук выключен (правый клик — включить)" : $"Громкость {state.Volume}% (колесо — громче/тише, правый клик — без звука)";
    }

    private async Task OnWheel(MouseWheelEventArgs e)
    {
        var step = VolumePopupWindow.WheelStep;
        var volume = Math.Clamp(_state.Volume + (e.Delta > 0 ? step : -step), 0, 100);
        _state = _state with { Volume = volume };
        if (_player is not null)
            await _player.SetVolumeAsync(volume);
    }
}
