using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YtmBar.Core;
using YtmBar.Shell;

namespace YtmBar.Tests;

/// <summary>
/// Снимки вкладки настроек без экрана владельца: окно за краем экрана, картинка через RenderTargetBitmap.
/// Запускается только с переменной YTMBAR_SHOT=&lt;папка&gt;: <c>dotnet test --filter SettingsShot</c>.
/// </summary>
public sealed class SettingsShotTests
{
    [Fact]
    public void SettingsShot()
    {
        var folder = Environment.GetEnvironmentVariable("YTMBAR_SHOT");
        if (string.IsNullOrEmpty(folder))
            return;
        Directory.CreateDirectory(folder);
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                Shoot(folder);
            }
            catch (Exception error)
            {
                failure = error;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }

    private static void Shoot(string folder)
    {
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var name in new[] { "Icons.xaml", "Controls.xaml", "Menus.xaml" })
            app.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(new Uri($"/YtmBar;component/Resources/{name}", UriKind.Relative)));

        var glass = Environment.GetEnvironmentVariable("YTMBAR_SHOT_STANDARD") is null;
        var store = new SettingsStore(TestFiles.File("shot"));
        var lava = Environment.GetEnvironmentVariable("YTMBAR_SHOT_LAVA") is not null;
        store.Save(new AppSettings { GlassWidgets = glass, HotkeysMore = "Mute=Ctrl+Alt+M", GlassLava = lava, StandardLava = lava, LavaPalette = lava ? LavaPalette.Custom : LavaPalette.Cover });
        var timer = new SleepTimer();
        var menu = new SettingsMenu(new SettingsService(store), () => { }, () => { }, () => { }, () => { }, () => { }, () => { }, _ => null,
            EditorScene.Empty, new SleepControl(timer, () => "a"), () => 180)
        {
            HotkeyBusy = a => a == HotkeyAction.Next,
        };
        var view = new SettingsView();
        var window = new Window
        {
            Width = 1500,
            Height = 1300,
            Left = -20000,
            Top = -20000,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false,
            ShowActivated = false,
            Content = view,
        };
        window.Show();
        view.Attach(menu, new SettingsService(store));
        view.Refresh();
        Pump();

        foreach (var section in menu.Sections())
        {
            Click(view, section.Title);
            if (section.Parts is { } parts)
            {
                foreach (var part in parts)
                {
                    Click(view, part.Title);
                    Save(window, Path.Combine(folder, $"{Safe(section.Title)}-{Safe(part.Title)}.png"));
                }
                continue;
            }
            Save(window, Path.Combine(folder, $"{Safe(section.Title)}.png"));
        }
        if (Environment.GetEnvironmentVariable("YTMBAR_SHOT_SLEEP") is { } minutes)
        {
            timer.Set(SleepChoice.Minutes, int.Parse(minutes), DateTime.Now, "a");
            Click(view, SettingsMenu.PlaybackSectionTitle);
            Save(window, Path.Combine(folder, "sleep-on.png"));
        }
        window.Close();
    }

    private static string Safe(string text) => string.Concat(text.Select(c => char.IsLetterOrDigit(c) ? c : '_'));

    // Раздел или часть: кнопка с тем же именем для экранного диктора.
    private static void Click(DependencyObject root, string name)
    {
        var button = Find(root).OfType<ToggleButton>().FirstOrDefault(b => AutomationProperties.GetName(b) == name);
        if (button is not null && button.IsChecked != true)
            button.IsChecked = true;
        Pump();
    }

    private static IEnumerable<DependencyObject> Find(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var deeper in Find(child))
                yield return deeper;
        }
    }

    private static void Save(Window window, string file)
    {
        Pump();
        var content = (FrameworkElement)window.Content;
        var bitmap = new RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(file);
        encoder.Save(stream);
    }

    private static void Pump()
    {
        for (var i = 0; i < 3; i++)
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => frame.Continue = false);
            Dispatcher.PushFrame(frame);
        }
    }
}
