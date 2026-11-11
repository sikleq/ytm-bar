using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using YtmBar.Core;
using YtmBar.Player;

namespace YtmBar.Shell;

/// <summary>Что блок громкости просит у приложения: показать ползунок при наведении, спрятать, закрепить по клику.</summary>
public sealed record VolumeBlockActions(Action HoverEnter, Action HoverLeave, Action Click);

/// <summary>
/// Блок громкости на панели задач рядом с виджетом. Наведение показывает ползунок, колесо — громкость,
/// правый клик — без звука, левый клик закрепляет ползунок открытым.
/// </summary>
public sealed class TaskbarVolume : TaskbarChildWindow
{
    public const double WidthDip = 40;
    private const double GlyphDip = 20;

    private readonly VolumeBlockActions _actions;
    private readonly Border _block;
    private readonly Path _glyph;
    private PlayerBridge? _player;
    private PlayerState _state = PlayerState.Empty;
    private Brush _blockBrush = Brushes.Transparent;
    private Brush _hoverBrush = Brushes.Transparent;

    public TaskbarVolume(VolumeBlockActions actions)
    {
        _actions = actions;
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
        _block.MouseEnter += (_, _) =>
        {
            _block.Background = _hoverBrush;
            _actions.HoverEnter();
        };
        _block.MouseLeave += (_, _) =>
        {
            _block.Background = _blockBrush;
            _actions.HoverLeave();
        };
        _block.MouseLeftButtonUp += (_, _) => _actions.Click();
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
        Release();
        _player = player;
        player.StateChanged += OnPlayerState;
        Apply(player.State);
    }

    private void OnPlayerState(object? sender, PlayerState state) => Apply(state);

    protected override void Release()
    {
        if (_player is not null)
            _player.StateChanged -= OnPlayerState;
    }

    public void ApplyLook(Color ink, BlockLook look)
    {
        _glyph.Fill = new SolidColorBrush(ink);
        _block.CornerRadius = new CornerRadius(look.Theme.Radius);
        _block.BorderThickness = new Thickness(look.Edge is null ? 0 : 1);
        _block.BorderBrush = look.Edge;
        look.Fit(_block, (fill, hover) =>
        {
            _blockBrush = fill;
            _hoverBrush = hover;
            _block.Background = _block.IsMouseOver ? hover : fill;
        });
    }

    private void Apply(PlayerState state)
    {
        _state = state;
        // Подсказки нет: при наведении над блоком появляется сам ползунок с процентами.
        _glyph.Data = (Geometry)Application.Current.FindResource(VolumePopupWindow.VolumeIcon(state));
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
