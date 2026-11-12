namespace YtmBar.Tests;

// Кадр лавы окна программы в файл: YTMBAR_LAVA_SHOT=<файл.png> dotnet test --filter PageLavaShot
public sealed class PageLavaShot
{
    [Fact]
    public void PageLavaFrame()
    {
        var file = Environment.GetEnvironmentVariable("YTMBAR_LAVA_SHOT");
        if (string.IsNullOrEmpty(file))
            return;
        var lamp = YtmBar.Shell.PageLava.NewLamp();
        lamp.Step(40);
        var pixels = new int[YtmBar.Shell.PageLava.PixelWidth * YtmBar.Shell.PageLava.PixelHeight];
        lamp.Render(pixels, YtmBar.Shell.PageLava.PixelWidth, YtmBar.Shell.PageLava.PixelHeight, YtmBar.Core.LavaPalettes.Preset(YtmBar.Core.LavaPalette.OrangeRed));
        var url = YtmBar.Shell.PageLava.Encode(pixels);
        File.WriteAllBytes(file, Convert.FromBase64String(url[(url.IndexOf(',') + 1)..]));
    }
}
