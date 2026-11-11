namespace YtmBar.Core;

/// <summary>
/// Прозрачность и скруглённые углы картинки лавы прямо в пикселях (Pbgra32, цвет уже умножен на прозрачность).
/// Так окну не нужно собирать полупрозрачный обрезанный слой на каждой перерисовке.
/// </summary>
public static class LavaMask
{
    /// <summary>Доля видимости каждой точки: <paramref name="alpha"/> внутри, плавный край в углах радиусом <paramref name="corner"/>.</summary>
    public static float[] Build(int width, int height, double alpha, double corner)
    {
        var mask = new float[width * height];
        var r = Math.Max(0, Math.Min(corner, Math.Min(width, height) / 2.0));
        for (int y = 0, i = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++, i++)
            {
                var px = x + 0.5;
                var py = y + 0.5;
                // Расстояние от точки до скруглённого прямоугольника: внутри отрицательное.
                var dx = Math.Max(Math.Max(r - px, px - (width - r)), 0);
                var dy = Math.Max(Math.Max(r - py, py - (height - r)), 0);
                var inside = r > 0 ? Math.Clamp(r - Math.Sqrt(dx * dx + dy * dy) + 0.5, 0, 1) : 1;
                mask[i] = (float)(alpha * inside);
            }
        }
        return mask;
    }

    public static void Apply(int[] pixels, float[] mask)
    {
        var count = Math.Min(pixels.Length, mask.Length);
        for (var i = 0; i < count; i++)
        {
            var k = mask[i];
            if (k >= 0.999f)
                continue;
            var p = pixels[i];
            var a = (int)(((p >> 24) & 0xFF) * k + 0.5f);
            var r = (int)(((p >> 16) & 0xFF) * k + 0.5f);
            var g = (int)(((p >> 8) & 0xFF) * k + 0.5f);
            var b = (int)((p & 0xFF) * k + 0.5f);
            pixels[i] = a << 24 | r << 16 | g << 8 | b;
        }
    }
}
