using System.Windows;
using System.Windows.Controls;

namespace YtmBar.Tests;

// Ошибка в шаблоне кнопки (не тот ресурс, не то имя части) видна только при запуске окна; здесь шаблоны собираются по-настоящему.
public sealed class DesignTemplatesTests
{
    [Theory]
    [InlineData("Menus.xaml", "SettingsSegment")]
    [InlineData("Menus.xaml", "SettingsSwatch")]
    [InlineData("Menus.xaml", "SettingsToggleChip")]
    [InlineData("Menus.xaml", "StageButton")]
    [InlineData("Menus.xaml", "SettingsTab")]
    [InlineData("Menus.xaml", "SettingsBack")]
    [InlineData("Menus.xaml", "SettingsNav")]
    [InlineData("Menus.xaml", "DarkButton")]
    [InlineData("Menus.xaml", "SettingsSwitch")]
    [InlineData("Menus.xaml", "SettingsChoiceCard")]
    [InlineData("Menus.xaml", "SettingsKeycap")]
    [InlineData("Menus.xaml", "SettingsClear")]
    [InlineData("Menus.xaml", "SettingsCombo")]
    [InlineData("Controls.xaml", "SiteIconButton")]
    [InlineData("Controls.xaml", "IconButton")]
    public void ButtonTemplate_BuildsAndShowsKeyboardFocusRing(string file, string key)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var resources = new ResourceDictionary();
                foreach (var name in new[] { "Icons.xaml", "Controls.xaml", "Menus.xaml" })
                    resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(new Uri($"/YtmBar;component/Resources/{name}", UriKind.Relative)));

                var style = (Style)resources[key];
                var control = (Control)Activator.CreateInstance(style.TargetType)!;
                var host = new Grid { Resources = resources };
                host.Children.Add(control);
                control.Style = style;
                Assert.True(control.ApplyTemplate());
                host.Measure(new Size(300, 100));
                host.Arrange(new Rect(0, 0, 300, 100));

                if (file is "Menus.xaml")
                {
                    var ring = new Control { Style = control.FocusVisualStyle };
                    Assert.True(ring.ApplyTemplate());
                }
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
}
