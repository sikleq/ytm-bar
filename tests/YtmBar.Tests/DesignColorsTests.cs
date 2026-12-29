using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using YtmBar.Core;
using YtmBar.Shell;

namespace YtmBar.Tests;

// Цвета и размеры макетов 29.12.2026: читаемость считается, а не оценивается на глаз.
public sealed class DesignColorsTests
{
    private const double Readable = 4.5;

    private static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            var x = v / 255.0;
            return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    private static double Contrast(Color a, Color b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static Color Over(Color top, double alpha, Color bottom)
    {
        byte Mix(byte t, byte b) => (byte)Math.Round(t * alpha + b * (1 - alpha));
        return Color.FromRgb(Mix(top.R, bottom.R), Mix(top.G, bottom.G), Mix(top.B, bottom.B));
    }

    private static readonly LavaColors Orange = new(new Rgb(0xD9, 0x65, 0x2F), new Rgb(0xB3, 0x26, 0x2C), new Rgb(0x4D, 0x3C, 0x14), new Rgb(0x33, 0x29, 0x0F));
    private static readonly LavaColors White = new(new Rgb(0xFF, 0xFF, 0xFF), new Rgb(0xF0, 0xF0, 0xF0), new Rgb(0x5D, 0x86, 0xAB), new Rgb(0x4A, 0x6A, 0x8A));
    private static readonly LavaColors Black = new(new Rgb(0, 0, 0), new Rgb(0x10, 0x10, 0x10), new Rgb(0xFF, 0xFF, 0xFF), new Rgb(0xE0, 0xE0, 0xE0));

    // Худший случай: под текстом сплошной цвет лампы, спорящий с текстом сильнее всех.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ArtistName_IsReadableOnAnyLava(bool light)
    {
        var panel = light ? Color.FromRgb(0xE6, 0xE6, 0xE6) : Color.FromRgb(0x20, 0x20, 0x20);
        var ink = PopupInk.Ink(light);
        foreach (var lamp in new[] { Orange, White, Black })
        {
            var shade = Wpf(WidgetShade.Color(lamp, light));
            for (var percent = 5; percent <= 100; percent += 5)
            {
                var lava = BlockLook.LavaOpacity(percent)!.Value;
                foreach (var color in new[] { lamp.Wax, lamp.WaxCool, lamp.Liquid, lamp.Background })
                {
                    var under = Over(shade, WidgetShade.Opacity(lamp, lava, light), Over(Wpf(color), lava, panel));
                    var text = Over(ink, WidgetShade.ArtistAlpha / 255.0, under);

                    Assert.True(Contrast(text, under) >= Readable, $"{percent} %: {Contrast(text, under):0.00}");
                }
            }
        }
    }

    private static Color Wpf(Rgb c) => Color.FromRgb(c.R, c.G, c.B);

    // Под оранжевой лавой подложка была такой же чёрной, как под белой, и выглядела плашкой.
    [Fact]
    public void Shade_IsOnlyAsStrongAsTheLampNeeds()
    {
        var lava = BlockLook.LavaOpacity(70)!.Value;

        Assert.InRange(WidgetShade.Opacity(Orange, lava, lightPanel: false), 0, 0.3);
        Assert.True(WidgetShade.Opacity(White, lava, lightPanel: false) > WidgetShade.Opacity(Orange, lava, lightPanel: false));
        Assert.NotEqual(new Rgb(0, 0, 0), WidgetShade.Color(Orange, lightPanel: false));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PopupColors_AreReadable(bool light)
    {
        var surface = PopupInk.Surface(light) with { A = 0xFF };

        Assert.True(Contrast(PopupInk.Ink(light), surface) >= Readable);
        Assert.True(Contrast(PopupInk.Subtle(light), surface) >= Readable);
        Assert.True(Contrast(PopupInk.Accent(light), surface) >= Readable);
        Assert.True(Contrast(PopupInk.Ink(light), PopupInk.Raised(light)) >= Readable);
    }

    // Значок высокий, низкий и широкий: высота одна, широкий не вылезает из своего места.
    [Theory]
    [InlineData(600, 720, 15)]
    [InlineData(600, 480, 15)]
    [InlineData(1200, 600, 10)]
    public void EvenGlyphs_ShareOneHeight(double width, double height, double drawn) =>
        Assert.Equal(drawn, height * Glyph.EvenScale(new Rect(10, 20, width, height), 20), 3);

    // Без лавы полоска начинается у названия: низ обложки остаётся за «открыть плеер». С лавой ход идёт во весь блок.
    [Fact]
    public void SongProgress_LineStartsAtTheTextWithoutLava()
    {
        (double, double) strip = default, lava = default, stripGaps = default, lavaGaps = default;
        var thread = new Thread(() =>
        {
            var progress = new SongProgress();
            progress.Arrange(new Rect(0, 0, 218, 40));
            progress.Show(null, 0, Colors.White, 9, TaskbarWidget.TextLeftDip);
            strip = progress.Line;
            stripGaps = progress.Gaps;
            progress.Show(Orange, 0.7, Colors.White, 9, TaskbarWidget.TextLeftDip);
            lava = progress.Line;
            lavaGaps = progress.Gaps;
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Equal((45, 163), strip);
        Assert.Equal((0, 218), lava);
        // Зона щелчка стоит по этим полям: без лавы за концом линии нажимать нечего, иначе песня заканчивалась.
        Assert.Equal((45, 10), stripGaps);
        Assert.Equal((0, 0), lavaGaps);
    }

    [Fact]
    public void TrayMenu_SongHasANameForScreenReaders()
    {
        var name = SettingsMenu.HeaderName(new SettingsEntry("Песня", Enabled: false, Note: "Исполнитель"));

        Assert.Equal("Песня, Исполнитель", name);
    }

    // Один цвет включённого на всю программу. Розовым осталось только сердечко визуализатора: это рисунок.
    [Fact]
    public void OldPinkAccent_IsGone()
    {
        var source = Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", "..", "src", "YtmBar");
        var pink = Directory.EnumerateFiles(source, "*.*", SearchOption.AllDirectories)
            .Where(f => Path.GetExtension(f) is ".cs" or ".xaml" or ".js" && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllText(f) is var text && (text.Contains("FF4E8C", StringComparison.OrdinalIgnoreCase) || text.Contains("0xFF, 0x4E, 0x8C")))
            .Select(Path.GetFileName);

        Assert.Equal(["TaskbarBars.cs"], pink);
    }

    private static string ThisFile([CallerFilePath] string path = "") => path;
}
