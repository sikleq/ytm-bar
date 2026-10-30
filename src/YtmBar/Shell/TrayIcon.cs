using System.Windows.Forms;
using YtmBar.Core;
using YtmBar.Player;

namespace YtmBar.Shell;

/// <summary>Значок в трее: показать окно, управление плеером, микс, настройки, выход.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ToolStripMenuItem _track;
    private readonly ToolStripMenuItem _playPause;
    private readonly ToolStripMenuItem _radio;
    private readonly ToolStripMenuItem _settings;
    private readonly System.Drawing.Icon _playingIcon = AppIcon.TrayIcon();
    private readonly System.Drawing.Icon _pausedIcon = AppIcon.TrayIcon(paused: true);
    private PlayerBridge? _player;

    public TrayIcon(Action showWindow, Action exitApp, SettingsMenu settingsMenu)
    {
        _track = new ToolStripMenuItem("Ничего не играет") { Enabled = false };
        _playPause = new ToolStripMenuItem("Играть", null, async (_, _) => await Run(p => p.PlayPauseAsync()));
        _radio = new ToolStripMenuItem("Включить или выключить микс", null, async (_, _) => await Run(p => p.ToggleMixAsync()));
        _settings = new ToolStripMenuItem("Настройки");

        var menu = new ContextMenuStrip();
        menu.Items.AddRange(
        [
            _track,
            new ToolStripSeparator(),
            _playPause,
            new ToolStripMenuItem("Следующий", null, async (_, _) => await Run(p => p.NextAsync())),
            new ToolStripMenuItem("Предыдущий", null, async (_, _) => await Run(p => p.PreviousAsync())),
            _radio,
            new ToolStripSeparator(),
            _settings,
            new ToolStripMenuItem("Открыть", null, (_, _) => showWindow()),
            new ToolStripMenuItem("Выход", null, (_, _) => exitApp()),
        ]);
        // Подменю настроек собирается при каждом открытии, чтобы галочки были свежими.
        menu.Opening += (_, _) =>
        {
            _settings.DropDownItems.Clear();
            settingsMenu.Fill(_settings.DropDownItems);
        };

        _icon = new NotifyIcon
        {
            Icon = _playingIcon,
            Text = "YTM Bar",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                showWindow();
        };
        Update(PlayerState.Empty);
    }

    public void Attach(PlayerBridge player)
    {
        _player = player;
        player.StateChanged += (_, state) => Update(state);
    }

    private void Update(PlayerState state)
    {
        _icon.Text = state.ToTrayText();
        // На паузе (и когда песни нет) значок тусклее, с жёлтым значком паузы.
        var icon = state.Playing ? _playingIcon : _pausedIcon;
        if (_icon.Icon != icon)
            _icon.Icon = icon;
        _track.Text = state.HasTrack ? state.ToTrayText() : "Ничего не играет";
        _playPause.Text = state.Playing ? "Пауза" : "Играть";
        _playPause.Enabled = state.HasTrack;
        _radio.Text = state.MixActive ? "Выключить микс" : "Включить микс по этой песне";
        _radio.Enabled = state.HasTrack;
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
