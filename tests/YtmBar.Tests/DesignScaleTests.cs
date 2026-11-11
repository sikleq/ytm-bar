using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace YtmBar.Tests;

// Общая шкала оформления (09.11.2026): правки вида легко откатить случайной вставкой, поэтому файлы читаются как текст.
public sealed class DesignScaleTests
{
    private static readonly string Source = Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", "..", "src", "YtmBar");

    private static string ThisFile([CallerFilePath] string path = "") => path;

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Source, .. parts]));

    private static string Style(string xaml, string key)
    {
        var start = xaml.IndexOf($"<Style x:Key=\"{key}\"", StringComparison.Ordinal);
        Assert.True(start >= 0, key);
        return xaml[start..xaml.IndexOf("</Style>", start, StringComparison.Ordinal)];
    }

    [Theory]
    [InlineData("SettingsSegment")]
    [InlineData("SettingsSwatch")]
    [InlineData("SettingsToggleChip")]
    [InlineData("StageButton")]
    [InlineData("SettingsTab")]
    [InlineData("SettingsBack")]
    [InlineData("SettingsNav")]
    [InlineData("DarkButton")]
    public void SettingsButtons_ShowFocusPressAndDisabled(string key)
    {
        var style = Style(Read("Resources", "Menus.xaml"), key);

        Assert.Contains("FocusVisualStyle\" Value=\"{StaticResource FocusRing", style);
        Assert.Contains("Property=\"IsPressed\"", style);
        Assert.Contains("PressScale", style);
        Assert.Contains("Property=\"IsEnabled\" Value=\"False\"", style);
    }

    [Fact]
    public void SiteButtonInSettings_GrowsOnHoverLikeWidgetButtons()
    {
        var style = Style(Read("Resources", "Controls.xaml"), "SiteIconButton");

        Assert.Contains("To=\"1.12\"", style);
    }

    [Fact]
    public void SiteButtons_GrowOnHoverAndRespectReducedMotion()
    {
        var script = Read("Assets", "player.js");

        Assert.Contains(".ytm-bar-bar-button:hover:not(:disabled) svg, .ytm-bar-nav-button:hover svg { transform: scale(1.12); }", script);
        Assert.Contains(".ytm-bar-bar-button svg, .ytm-bar-nav-button svg { transition: none; }", script);
    }

    [Fact]
    public void TextSizes_StayOnTheScale()
    {
        string[] files = ["Resources/Menus.xaml", "Resources/Controls.xaml", "Shell/FlyoutWindow.xaml", "Shell/TaskbarWidget.xaml", "Shell/VolumePopupWindow.xaml", "MainWindow.xaml"];
        string[] scale = ["12", "14", "20", "28"];

        foreach (var file in files)
        {
            foreach (Match match in Regex.Matches(Read(file.Split('/')), "FontSize(?:\" Value)?=\"([0-9.]+)\""))
                Assert.True(scale.Contains(match.Groups[1].Value), $"{file}: {match.Value}");
        }
    }

    [Fact]
    public void WidgetAndPlayer_StartWithTheSameBlockOpacity()
    {
        foreach (var file in new[] { "TaskbarWidget.xaml", "FlyoutWindow.xaml" })
        {
            var xaml = Read("Shell", file);
            Assert.Contains("x:Key=\"Block\" Color=\"#14FFFFFF\"", xaml);
            Assert.Contains("x:Key=\"BlockHover\" Color=\"#1FFFFFFF\"", xaml);
        }
    }
}
