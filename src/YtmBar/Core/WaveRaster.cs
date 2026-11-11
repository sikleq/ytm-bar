namespace YtmBar.Core;

/// <summary>
/// Сглаженные линии с круглыми концами и стыками прямо в пикселях картинки (Pbgra32, цвет уже умножен на прозрачность).
/// Так визуализатор рисует «Волну»: WPF раскладывал обводку каждой линии в фигуру процессором на каждом кадре, и шесть линий
/// стоили больше половины всей цены окна визуализатора (замер 11.11.2026: ~85 из ~150 млн тактов в секунду).
/// Покрытие пикселя — по расстоянию от его центра до ломаной: полпикселя размытия по краю, как у сглаживания WPF.
/// </summary>
public sealed class WaveRaster
{
    private float[] _cover = [];

    public int Width { get; private set; }

    public int Height { get; private set; }

    public int[] Pixels { get; private set; } = [];

    public void Resize(int width, int height)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        if (width == Width && height == Height)
            return;
        Width = width;
        Height = height;
        Pixels = new int[width * height];
        _cover = new float[width * height];
    }

    public void Clear() => Array.Clear(Pixels);

    /// <summary>Одна линия поверх нарисованного.</summary>
    /// <param name="xs">Точки ломаной в пикселях картинки.</param>
    /// <param name="thickness">Толщина в пикселях.</param>
    /// <param name="columns">Цвет 0xRRGGBB для каждого столбца пикселей (градиент слева направо).</param>
    /// <param name="opacity">Прозрачность всей линии 0..1: места, где линия заходит сама на себя, не темнеют вдвое.</param>
    public void Stroke(ReadOnlySpan<double> xs, ReadOnlySpan<double> ys, double thickness, ReadOnlySpan<int> columns, double opacity)
    {
        if (xs.Length < 2 || xs.Length != ys.Length || columns.Length < Width || opacity <= 0)
            return;
        var reach = thickness / 2 + 0.5;
        _touched = 0;
        for (var i = 0; i + 1 < xs.Length; i++)
            Cover(xs[i], ys[i], xs[i + 1], ys[i + 1], reach);
        Composite(columns, (float)Math.Min(1, opacity));
    }

    // Пиксели, которых линия коснулась: смешиваются только они, а не весь прямоугольник вокруг волны.
    private int[] _touchedIndex = [];
    private int _touched;

    // Покрытие одного отрезка: в каждом пикселе остаётся наибольшее из покрытий отрезков, стыки не накладываются.
    private void Cover(double x0, double y0, double x1, double y1, double reach)
    {
        if (_touchedIndex.Length != _cover.Length)
            _touchedIndex = new int[_cover.Length];
        var reach2 = reach * reach;
        var left = Math.Max(0, (int)Math.Floor(Math.Min(x0, x1) - reach));
        var right = Math.Min(Width - 1, (int)Math.Ceiling(Math.Max(x0, x1) + reach));
        var top = Math.Max(0, (int)Math.Floor(Math.Min(y0, y1) - reach));
        var bottom = Math.Min(Height - 1, (int)Math.Ceiling(Math.Max(y0, y1) + reach));
        var dx = x1 - x0;
        var dy = y1 - y0;
        var length2 = dx * dx + dy * dy;
        for (var py = top; py <= bottom; py++)
        {
            var cy = py + 0.5;
            var row = py * Width;
            for (var px = left; px <= right; px++)
            {
                var cx = px + 0.5;
                var t = length2 > 0 ? Math.Clamp(((cx - x0) * dx + (cy - y0) * dy) / length2, 0, 1) : 0;
                var ex = x0 + t * dx - cx;
                var ey = y0 + t * dy - cy;
                var d2 = ex * ex + ey * ey;
                if (d2 >= reach2)
                    continue;
                var c = reach - Math.Sqrt(d2);
                var value = c >= 1 ? 1f : (float)c;
                var i = row + px;
                if (_cover[i] == 0)
                    _touchedIndex[_touched++] = i;
                if (value > _cover[i])
                    _cover[i] = value;
            }
        }
    }

    private void Composite(ReadOnlySpan<int> columns, float opacity)
    {
        for (var k = 0; k < _touched; k++)
        {
            var i = _touchedIndex[k];
            var a = _cover[i] * opacity;
            _cover[i] = 0;
            var rgb = columns[i % Width];
            Pixels[i] = Over(Pixels[i], (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF, a);
        }
        _touched = 0;
    }

    /// <summary>Цвет с прозрачностью <paramref name="a"/> поверх пикселя (оба с умноженным цветом).</summary>
    public static int Over(int under, int r, int g, int b, float a)
    {
        var keep = 1 - a;
        var outA = a * 255 + ((under >> 24) & 0xFF) * keep;
        var outR = r * a + ((under >> 16) & 0xFF) * keep;
        var outG = g * a + ((under >> 8) & 0xFF) * keep;
        var outB = b * a + (under & 0xFF) * keep;
        return (Byte(outA) << 24) | (Byte(outR) << 16) | (Byte(outG) << 8) | Byte(outB);
    }

    private static int Byte(float value) => (int)Math.Clamp(MathF.Round(value), 0, 255);

    /// <summary>
    /// Цвет каждого столбца по точкам градиента слева направо (Offset 0..1 по всей ширине), между точками — по прямой,
    /// за крайними — цвет крайней точки, как у LinearGradientBrush.
    /// </summary>
    public static int[] Columns(IReadOnlyList<(Rgb Color, double Offset)> stops, int width)
    {
        var result = new int[Math.Max(1, width)];
        if (stops.Count == 0)
            return result;
        var sorted = stops.OrderBy(s => s.Offset).ToArray();
        for (var x = 0; x < result.Length; x++)
        {
            var f = (x + 0.5) / result.Length;
            var next = Array.FindIndex(sorted, s => s.Offset >= f);
            Rgb color;
            if (next <= 0)
            {
                color = next == 0 ? sorted[0].Color : sorted[^1].Color;
            }
            else
            {
                var (a, b) = (sorted[next - 1], sorted[next]);
                var t = b.Offset > a.Offset ? (f - a.Offset) / (b.Offset - a.Offset) : 1;
                color = new Rgb(Mix(a.Color.R, b.Color.R, t), Mix(a.Color.G, b.Color.G, t), Mix(a.Color.B, b.Color.B, t));
            }
            result[x] = (color.R << 16) | (color.G << 8) | color.B;
        }
        return result;
    }

    private static byte Mix(byte a, byte b, double t) => (byte)Math.Clamp(Math.Round(a + (b - a) * t), 0, 255);
}
