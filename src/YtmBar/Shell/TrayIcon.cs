using System.Windows.Forms;
using YtmBar.Core;
using YtmBar.Player;

namespace YtmBar.Shell;

/// <summary>
/// Значок в трее: левый клик показывает окно, правый — тёмное меню (песня, управление плеером, микс,
/// история действий, настройки, выход). Меню то же, что у виджета (<see cref="SettingsMenu"/>).
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly SettingsMenu _menu;
    private readonly System.Drawing.Icon _playingIcon = AppIcon.TrayIcon();
    private readonly System.Drawing.Icon _pausedIcon = AppIcon.TrayIcon(paused: true);
    private PlayerBridge? _player;
    private PlayerState _state = PlayerState.Empty;

    public TrayIcon(Action showWindow, SettingsMenu settingsMenu)
    {
        _menu = settingsMenu;
        _icon = new NotifyIcon
        {
            Icon = _pausedIcon,
            Text = "YTM Bar",
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                showWindow();
            else if (e.Button == MouseButtons.Right)
                ShowMenu();
        };
        Update(PlayerState.Empty);
    }

    public void Attach(PlayerBridge player)
    {
        _player = player;
        player.StateChanged += (_, state) => Update(state);
    }

    // Меню собирается заново при каждом открытии: название песни, «Пауза/Играть» и галочки всегда свежие.
    private void ShowMenu()
    {
        var hasTrack = _state.HasTrack;
        _menu.ShowTrayMenu(
        [
            hasTrack ? new TrayItem(_state.Title, Enabled: false, Note: _state.Artist.Length > 0 ? _state.Artist : null) : new TrayItem("Ничего не играет", Enabled: false),
            new TrayItem("-"),
            new TrayItem(_state.Playing ? "Пауза" : "Играть", async () => await Run(p => p.PlayPauseAsync()), hasTrack),
            new TrayItem("Предыдущая песня", async () => await Run(p => p.PreviousAsync()), hasTrack),
            new TrayItem("Следующая песня", async () => await Run(p => p.NextAsync()), hasTrack),
            new TrayItem(_state.MixActive ? "Выключить микс" : "Включить микс по этой песне",
                async () => await Run(p => p.ToggleMixAsync()), hasTrack),
        ]);
    }

    private void Update(PlayerState state)
    {
        _state = state;
        _icon.Text = state.ToTrayText();
        // На паузе (и когда песни нет) значок тусклее, с жёлтым значком паузы.
        var icon = state.Playing ? _playingIcon : _pausedIcon;
        if (_icon.Icon != icon)
            _icon.Icon = icon;
    }

    private async Task Run(Func<PlayerBridge, Task<bool>> command)
    {
        if (_player is not null)
            await command(_player);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _playingIcon.Dispose();
        _pausedIcon.Dispose();
    }
}
