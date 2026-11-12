namespace YtmBar.Core;

/// <summary>Цвета лавовой лампы: горячий и остывший воск, жидкость (вода) и фон сверху, куда свет лампы не доходит.</summary>
public readonly record struct LavaColors(Rgb Wax, Rgb WaxCool, Rgb Liquid, Rgb Background)
{
    /// <summary>Плавный переход от одних цветов к другим: новая песня не перекрашивает лампу одним кадром.</summary>
    public static LavaColors Mix(LavaColors from, LavaColors to, double t) =>
        new(Mix(from.Wax, to.Wax, t), Mix(from.WaxCool, to.WaxCool, t), Mix(from.Liquid, to.Liquid, t), Mix(from.Background, to.Background, t));

    private static Rgb Mix(Rgb a, Rgb b, double t) => new(Lerp(a.R, b.R, t), Lerp(a.G, b.G, t), Lerp(a.B, b.B, t));

    private static byte Lerp(byte a, byte b, double t) => (byte)Math.Round(a + (b - a) * Math.Clamp(t, 0, 1));
}

/// <summary>Готовые лампы (такие продают на самом деле), лампа в цвет обложки и свои цвета.</summary>
public enum LavaPalette
{
    Cover,
    Classic,
    BlueWhite,
    Purple,
    GreenBlue,
    WhiteBlue,
    OrangeRed,
    Custom,
}

public static class LavaPalettes
{
    public const double MinSpeed = 0.25;
    public const double MaxSpeed = 3;

    /// <summary>Порядок и названия для настроек; «Свои цвета» идут последними.</summary>
    public static readonly IReadOnlyList<(LavaPalette Palette, string Text)> Choices =
    [
        (LavaPalette.Cover, "Под цвет обложки"),
        (LavaPalette.Classic, "Красный в жёлтом"),
        (LavaPalette.BlueWhite, "Синий в белом"),
        (LavaPalette.Purple, "Фиолетовый"),
        (LavaPalette.GreenBlue, "Зелёный в синем"),
        (LavaPalette.WhiteBlue, "Белый в синем"),
        (LavaPalette.OrangeRed, "Оранжевый в красном"),
        (LavaPalette.Custom, "Свои цвета"),
    ];

    // Цвета наброска, который выбрал владелец 11.11.2026: они же запасные, пока обложка не загрузилась.
    private static readonly LavaColors Fallback = Make(new Rgb(255, 138, 31), new Rgb(255, 79, 154), new Rgb(44, 78, 214));

    public static LavaColors For(AppSettings settings, IReadOnlyList<Rgb> cover) => settings.LavaPalette switch
    {
        LavaPalette.Cover => FromCover(cover),
        LavaPalette.Custom => Custom(settings),
        var preset => Preset(preset),
    };

    public static double Speed(AppSettings settings) =>
        double.IsFinite(settings.LavaSpeed) ? Math.Clamp(settings.LavaSpeed, MinSpeed, MaxSpeed) : 1;

    public static LavaColors Preset(LavaPalette palette) => palette switch
    {
        LavaPalette.Classic => Make(new Rgb(255, 110, 40), new Rgb(200, 30, 30), new Rgb(205, 150, 30)),
        LavaPalette.BlueWhite => Make(new Rgb(90, 200, 255), new Rgb(30, 80, 230), new Rgb(150, 170, 205)),
        LavaPalette.Purple => Make(new Rgb(255, 120, 225), new Rgb(160, 50, 255), new Rgb(60, 25, 120)),
        LavaPalette.GreenBlue => Make(new Rgb(200, 255, 90), new Rgb(40, 200, 110), new Rgb(15, 70, 110)),
        LavaPalette.WhiteBlue => Make(new Rgb(255, 250, 235), new Rgb(200, 215, 240), new Rgb(25, 55, 170)),
        LavaPalette.OrangeRed => Make(new Rgb(255, 200, 60), new Rgb(255, 110, 20), new Rgb(150, 20, 30)),
        _ => Fallback,
    };

    /// <summary>Жидкость — самый заметный цвет обложки, воск — следующие два. Одноцветная обложка даёт воск светлее жидкости.</summary>
    public static LavaColors FromCover(IReadOnlyList<Rgb> cover)
    {
        if (cover.Count == 0)
            return Fallback;
        var liquid = cover[0];
        var wax = cover.Count > 1 ? cover[1] : Lighter(liquid);
        var cool = cover.Count > 2 ? cover[2] : Cooled(wax);
        return Make(wax, cool, liquid);
    }

    /// <summary>Свои цвета: шарики, вода и фон; остывший воск — тот же цвет темнее. Испорченная запись даёт цвета наброска.</summary>
    public static LavaColors Custom(AppSettings settings)
    {
        var wax = Rgb.FromHex(settings.LavaWax) ?? Fallback.Wax;
        var liquid = Rgb.FromHex(settings.LavaLiquid) ?? Fallback.Liquid;
        var background = Rgb.FromHex(settings.LavaBackground) ?? Deep(liquid);
        return new LavaColors(wax, Cooled(wax), liquid, background);
    }

    private static LavaColors Make(Rgb wax, Rgb cool, Rgb liquid) => new(wax, cool, liquid, Deep(liquid));

    /// <summary>Фон над жидкостью: тот же оттенок, почти чёрный.</summary>
    public static Rgb Deep(Rgb liquid) => new((byte)(liquid.R * 0.10 + 3), (byte)(liquid.G * 0.10 + 4), (byte)(liquid.B * 0.10 + 8));

    private static Rgb Cooled(Rgb wax) => new((byte)(wax.R * 0.72), (byte)(wax.G * 0.62), (byte)(wax.B * 0.8));

    private static Rgb Lighter(Rgb c) => new((byte)(c.R + (255 - c.R) * 0.55), (byte)(c.G + (255 - c.G) * 0.5), (byte)(c.B + (255 - c.B) * 0.4));
}

/// <summary>Одна капля воска. Координаты в dip от левого верхнего угла, высота лампы — <see cref="LavaSim.Height"/>.</summary>
public sealed class LavaBlob
{
    internal double R, Base, X, Y, Vy, Tx, Ty, Temp, Launch, Kh, Kc, Vm, P1, P2, P3, P4, F1, F2, F3, F4, Amp, Ra, Rb, Sx = 1;
    internal bool Free;

    public double Radius => R;
    public double Top => Y;
    public bool Rising => Free;
}

/// <summary>
/// Лавовая лампа (набросок Fable 5.2, выбран владельцем 11.11.2026). Капля греется в воске у дна и держится в нём, пока не прогреется,
/// потом отрывается с шеей, всплывает, остывает под крышкой и тонет. Воск на дне один на всех: ушли капли — масса оседает.
/// Рисунок: поле капель и воска, край сглажен по самому полю, свет лампы идёт снизу сквозь воск. Тепло лампы постоянное:
/// от музыки лампа не зависит (просьба владельца 11.11.2026). Высота всегда 40 dip: под неё подобраны все числа.
/// </summary>
public sealed class LavaSim
{
    public const double Height = 40;
    private const double Threshold = 0.368;
    private const double Heat = 0.55;
    private const double MaxRise = 6;
    private const double TailLag = 1.5;
    private const double StickyTailLag = 3.4;
    private const double LevelLow = 5.5;
    private const double LevelHigh = 10;
    private const double MaxStep = 0.05;
    // Нагрев у дна и остывание под крышкой. С 0,20 и 0,050 капля стояла под крышкой до 12 с и делала два подъёма в минуту:
    // на панели движение было почти не видно (владелец, 11.11.2026). С 0,6 и 0,15 под крышкой до 6 с, 2,4 подъёма в минуту
    // (замер 12.11.2026, 600 с, ширина 64 и 320; тест Blob_DoesNotHangUnderTheLid).
    private const double HeatRate = 0.6;
    private const double CoolRate = 0.15;
    private static readonly double[] Sizes = [8, 12, 7, 10.5, 9, 11, 7.5];

    private readonly LavaBlob[] _blobs;
    private double _t;
    private double _level = 8;
    // Слой воска на дне мельчает вместе с каплями: иначе у мелких капель дно было толстым.
    private readonly double _levelScale = 1;
    private float[] _field = [];
    private float[] _warmth = [];
    private double[] _surface = [];

    /// <param name="width">Ширина в dip при высоте 40.</param>
    /// <param name="perBlob">Сколько dip ширины приходится на одну каплю.</param>
    /// <param name="sizeScale">Размер капель: 1 — как под стеклом блока; меньше — мельче (фон окна программы).</param>
    public LavaSim(double width, int seed = 11, double perBlob = 40, double sizeScale = 1)
    {
        Width = Math.Max(10, width);
        _levelScale = Math.Clamp(sizeScale, 0.3, 1.5);
        _level *= _levelScale;
        var random = new Mulberry((uint)seed);
        var count = Math.Max(2, (int)Math.Round(Width / perBlob));
        _blobs = new LavaBlob[count];
        for (var i = 0; i < count; i++)
        {
            var r = Sizes[(i + seed) % Sizes.Length] * _levelScale;
            var x = (i + 0.5) * Width / count;
            _blobs[i] = new LavaBlob
            {
                R = r, Base = x, X = x, Y = Height + r * 0.3, Tx = x, Ty = Height + r * 0.3,
                Temp = 0.25 + random.Next() * 0.4, Launch = 0.66 + random.Next() * 0.1,
                Kh = 0.75 + random.Next() * 0.6, Kc = 0.75 + random.Next() * 0.6, Vm = 0.8 + random.Next() * 0.45,
                P1 = random.Next() * 6.28, P2 = random.Next() * 6.28, P3 = random.Next() * 6.28, P4 = random.Next() * 6.28,
                F1 = 0.021 + random.Next() * 0.02, F2 = 0.26 + random.Next() * 0.2, F3 = 0.17 + random.Next() * 0.13, F4 = 0.035 + random.Next() * 0.03,
                Amp = Math.Min(9, Width / count * 0.3), Ra = r, Rb = r * 0.6,
            };
        }
    }

    public double Width { get; }

    public IReadOnlyList<LavaBlob> Blobs => _blobs;

    /// <summary>Поле воска в точке последнего кадра, в долях порога: от 1 и выше — воск, меньше — жидкость.</summary>
    public double WaxAt(int index) => _field[index] / Threshold;

    /// <summary>
    /// Сдвинуть лампу на <paramref name="seconds"/> вперёд (крупный шаг делится на мелкие). <paramref name="beat"/> 0..1 — бас:
    /// подталкивает капли вверх, и они подпрыгивают в такт (лава под полосками визуализатора, просьба владельца 11.11.2026).
    /// </summary>
    public void Step(double seconds, double beat = 0)
    {
        beat = double.IsFinite(beat) ? Math.Clamp(beat, 0, 1) : 0;
        while (seconds > 1e-6)
        {
            var dt = Math.Min(MaxStep, seconds);
            StepOnce(dt, beat);
            seconds -= dt;
        }
    }

    // Толчок баса, dip/с²: на громком ударе капля на дне подскакивает на несколько точек и оседает обратно.
    private const double BeatLift = 90;

    private void StepOnce(double dt, double beat)
    {
        _t += dt;
        var t = _t;
        double home = 0, volume = 0;
        foreach (var b in _blobs)
        {
            var yTop = b.R * 0.80 + 2;
            var yBottom = Height + b.R * 0.18;
            // Тепло: греется в воске у дна, остывает в жидкости, сильнее под крышкой.
            var zone = Smooth(Height - 15, Height - 3, b.Y);
            var bias = 0.13 * Math.Sin(t * b.F4 + b.P4) + 0.06 * Math.Sin(t * b.F4 * 2.7 + b.P1);
            var want = Math.Clamp(0.36 + 0.85 * Heat + bias, 0.12, 1);
            b.Temp += zone * HeatRate * b.Kh * (0.35 + Heat) * (want - b.Temp) * dt;
            b.Temp -= (1 - zone) * CoolRate * b.Kc * (0.2 + 0.8 * Math.Pow(Math.Clamp(1 - b.Y / Height, 0, 1), 1.5)) * dt;
            b.Temp = Math.Clamp(b.Temp, 0.12, 1);
            // Отрыв: воск держит каплю, пока она не прогреется; остывшую и упавшую ловит снова.
            if (!b.Free && b.Temp > b.Launch)
                b.Free = true;
            if (b.Free && b.Temp < 0.45 && b.Y > Height - 4)
                b.Free = false;
            double target;
            if (b.Free)
            {
                target = -Math.Clamp((b.Temp - 0.5) * 4, -1, 1) * MaxRise * b.Vm * (0.65 + 0.6 * Heat);
                target *= target < 0 ? Math.Clamp((b.Y - yTop) / 9, 0, 1) : Math.Clamp((yBottom - b.Y) / 7, 0, 1);
                if (b.Y < yTop)
                    target += (yTop - b.Y) * 1.2;
            }
            else
            {
                // Тёплая капля набухает бугром, пока её держит воск.
                target = (yBottom - b.R * 0.55 * Smooth(0.3, b.Launch, b.Temp) - b.Y) * 0.6;
            }
            b.Vy += (target - b.Vy) * dt / 1.1;
            b.Vy -= beat * BeatLift * dt;
            b.Y += b.Vy * dt;
            // Крышка: на долгом басе капли иначе вылетали за верх лампы (тест Beat_KeepsBlobsInsideTheLamp).
            if (b.Y < yTop - 1)
            {
                b.Y = yTop - 1;
                b.Vy = Math.Max(0, b.Vy);
            }
            var homeX = b.Base + b.Amp * Math.Sin(t * b.F1 + b.P1) + b.Amp * 0.4 * Math.Sin(t * b.F1 * 2.3 + b.P2);
            b.X += (homeX - b.X) * dt / 6;
            // Хвост отстаёт от капли; пока он в воске, воск его держит, и тянется шея.
            var inWax = b.Ty > Height - _level - 1;
            var lag = (inWax && b.Vy < -0.3 ? StickyTailLag : TailLag) * Math.Min(1, 0.35 + 0.065 * b.R);
            b.Tx += (b.X - b.Tx) * dt / lag;
            b.Ty += (b.Y - b.Ty) * dt / lag;
            double ex = b.Tx - b.X, ey = b.Ty - b.Y, length = Math.Sqrt(ex * ex + ey * ey), maxLength = b.R * 2.3;
            if (length > maxLength)
            {
                b.Tx = b.X + ex / length * maxLength;
                b.Ty = b.Y + ey / length * maxLength;
                length = maxLength;
            }
            // Живая форма: медленное «дыхание», растяжение по ходу, приплюснутость под крышкой.
            var stretch = length / b.R;
            var breathe = 1 + 0.045 * Math.Sin(t * b.F2 + b.P2);
            b.Ra = b.R * breathe / Math.Sqrt(1 + 0.26 * stretch);
            b.Rb = b.Ra * (1 - 0.56 * Smooth(0, 2.0, stretch));
            var press = Math.Clamp(1 - (b.Y - yTop) / 8, 0, 1);
            b.Sx = (1 + 0.26 * press * press) * (1 + 0.07 * Math.Sin(t * b.F3 + b.P3));
            var weight = b.R * b.R;
            volume += weight;
            home += weight * Smooth(Height - 17, Height - 2, b.Y);
        }
        var level = (LevelLow + (LevelHigh - LevelLow) * (home / volume)) * _levelScale;
        _level += (level - _level) * dt / 2.5;
    }

    /// <summary>Нарисовать кадр в <paramref name="pixels"/> (Pbgra32, непрозрачные) размером <paramref name="pixelWidth"/>×<paramref name="pixelHeight"/>.</summary>
    public void Render(int[] pixels, int pixelWidth, int pixelHeight, LavaColors colors)
    {
        if (pixels.Length < pixelWidth * pixelHeight)
            throw new ArgumentException("Буфер меньше картинки", nameof(pixels));
        var count = pixelWidth * pixelHeight;
        if (_field.Length != count)
        {
            _field = new float[count];
            _warmth = new float[count];
        }
        if (_surface.Length != pixelWidth)
            _surface = new double[pixelWidth];
        var scaleX = Width / pixelWidth;
        var scaleY = Height / pixelHeight;
        FillField(pixelWidth, pixelHeight, scaleX, scaleY);
        Shade(pixels, pixelWidth, pixelHeight, colors);
    }

    private void FillField(int pw, int ph, double scaleX, double scaleY)
    {
        const double poolSoftness = 3.0;
        var calm = 0.35 + 0.65 * Heat;
        for (var x = 0; x < pw; x++)
        {
            var X = (x + 0.5) * scaleX;
            _surface[x] = Height - _level - calm * 1.1 * Math.Sin(X * 0.043 + _t * 0.10) - calm * 0.8 * Math.Sin(X * 0.019 - _t * 0.063 + 1.3);
        }
        var poolTemp = 0.42 + 0.5 * Heat;
        var shapes = _blobs.Select(Shape.From).ToArray();
        var active = new int[shapes.Length];
        for (int y = 0, i = 0; y < ph; y++)
        {
            var Y = (y + 0.5) * scaleY;
            // Капли далеко от строки на неё не влияют: считаем только те, что рядом (кадр втрое дешевле).
            var count = 0;
            for (var k = 0; k < shapes.Length; k++)
            {
                var dy = (Y - shapes[k].Y) * shapes[k].Sx;
                if (dy <= shapes[k].Reach && dy >= -shapes[k].Reach)
                    active[count++] = k;
            }
            for (var x = 0; x < pw; x++, i++)
            {
                var X = (x + 0.5) * scaleX;
                var depth = Y - _surface[x];
                var pool = depth < 0 ? (depth < -12 ? 0 : Threshold * Math.Exp(depth / poolSoftness)) : Threshold * (1 + depth / poolSoftness);
                if (pool > 1.5)
                    pool = 1.5;
                double f = pool, warmth = pool * poolTemp;
                for (var n = 0; n < count; n++)
                {
                    ref readonly var s = ref shapes[active[n]];
                    var dx = (X - s.X) * s.InvSx;
                    if (dx > s.Reach || dx < -s.Reach)
                        continue;
                    var dy = (Y - s.Y) * s.Sx;
                    // Капля — капсула от головы к хвосту: расстояние до её поверхности, голова плавно переходит в хвост.
                    var along = Math.Clamp((dx * s.Ex + dy * s.Ey) * s.InvLength2, 0, 1);
                    double qx = dx - s.Ex * along, qy = dy - s.Ey * along;
                    var radius = s.Ra + (s.Rb - s.Ra) * along * along * (3 - 2 * along);
                    var m = (Math.Sqrt(qx * qx + qy * qy) - radius) * s.InvRa + 1;
                    if (m > FieldCutoff)
                        continue;
                    if (m < 0)
                        m = 0;
                    var v = Math.Exp(-m * m);
                    f += v;
                    warmth += v * s.Temp;
                }
                _field[i] = (float)f;
                _warmth[i] = (float)(warmth / f);
            }
        }
    }

    // Дальше вклад капли меньше 0,2 % порога: на картинке не виден.
    private const double FieldCutoff = 2.6;

    // Степени в тени считаются по таблице: Math.Pow на каждом пикселе был главной ценой кадра.
    private const int PowSteps = 256;
    private static readonly double[] Tilt = Table(t => Math.Pow(1 - t, 0.8));

    private static double[] Table(Func<double, double> f) => Enumerable.Range(0, PowSteps + 1).Select(i => f((double)i / PowSteps)).ToArray();

    private static double Lookup(double[] table, double t) => table[(int)(Math.Clamp(t, 0, 1) * PowSteps + 0.5)];

    private void Shade(int[] pixels, int pw, int ph, LavaColors colors)
    {
        var liquid = colors.Liquid;
        var hot = colors.Wax;
        var cool = colors.WaxCool;
        var deep = colors.Background;
        double midR = liquid.R * 0.70, midG = liquid.G * 0.70, midB = liquid.B * 0.70;
        const double shadeK = 0.62;
        double glowR = Mix(hot.R, 255, 0.45), glowG = Mix(hot.G, 235, 0.55), glowB = Mix(hot.B, 170, 0.45);
        for (int y = 0, i = 0; y < ph; y++)
        {
            var by = (y + 0.5) / ph;
            var by2 = by * by;
            var up = y > 0 ? -pw : 0;
            var down = y < ph - 1 ? pw : 0;
            var lit = 0.20 + 0.58 * by * Math.Sqrt(by);
            double baseR = Mix(deep.R, midR, lit), baseG = Mix(deep.G, midG, lit), baseB = Mix(deep.B, midB, lit);
            var bottomGlow = 0.55 * Smooth(0.72, 1.0, by);
            for (var x = 0; x < pw; x++, i++)
            {
                var f = _field[i];
                var warmth = _warmth[i];
                var gx = (_field[i + (x < pw - 1 ? 1 : 0)] - _field[i - (x > 0 ? 1 : 0)]) * 0.5;
                var gy = (_field[i + down] - _field[i + up]) * 0.5;
                var g = Math.Sqrt(gx * gx + gy * gy) + 1e-4;
                var a = Math.Clamp((f - Threshold) / g + 0.5, 0, 1);   // край шириной в один пиксель
                // Жидкость: темнее сверху, светится от лампы снизу. Вокруг воска её не подкрашиваем: ореол вокруг шаров
                // читался как лишний слой свечения (просьба владельца 11.11.2026).
                var k = Smooth(0.25, 0.85, warmth);
                double wr = Mix(cool.R, hot.R, k), wg = Mix(cool.G, hot.G, k), wb = Mix(cool.B, hot.B, k);
                double r = baseR, gr = baseG, bl = baseB;
                if (a > 0)
                {
                    var u = Math.Clamp((f - Threshold) / 0.60, 0, 1);   // 0 у края, 1 в толще
                    var tilt = Lookup(Tilt, u);
                    var facing = gy / g * -tilt;                       // +1: бок смотрит вниз, на лампу
                    var body = 0.90 + 0.13 * u;
                    var under = Math.Clamp(Math.Clamp(facing, 0, 1) * (0.34 + 0.40 * by2) + bottomGlow, 0, 0.85);
                    var top = Math.Clamp(-facing, 0, 1) * 0.34;
                    double cr = Mix(wr * body, glowR, under), cg = Mix(wg * body, glowG, under), cb = Mix(wb * body, glowB, under);
                    cr = Mix(cr, wr * shadeK * 0.92 + liquid.R * 0.10, top);
                    cg = Mix(cg, wg * shadeK * 0.80 + liquid.G * 0.10, top);
                    cb = Mix(cb, wb * shadeK + liquid.B * 0.16, top);
                    var thin = 1 - u;
                    var rim = thin * thin * thin * 0.16 * (0.6 + 0.4 * facing);   // тонкий воск у края просвечивает
                    cr += (255 - cr) * rim;
                    cg += (240 - cg) * rim;
                    cb += (225 - cb) * rim;
                    r = Mix(r, cr, a);
                    gr = Mix(gr, cg, a);
                    bl = Mix(bl, cb, a);
                }
                var noise = ((x * 7 + y * 13) & 3) * 0.4 - 0.6;   // против полос в плавном градиенте
                pixels[i] = unchecked((int)0xFF000000) | Byte(r + noise) << 16 | Byte(gr + noise) << 8 | Byte(bl + noise);
            }
        }
    }

    private static int Byte(double v) => v <= 0 ? 0 : v >= 255 ? 255 : (int)v;

    private static double Mix(double a, double b, double t) => a + (b - a) * t;

    private static double Smooth(double a, double b, double v)
    {
        var t = Math.Clamp((v - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }

    private readonly record struct Shape(double X, double Y, double InvSx, double Sx, double Ex, double Ey, double InvLength2,
        double Ra, double Rb, double InvRa, double Temp, double Reach)
    {
        public static Shape From(LavaBlob b)
        {
            var invSx = 1 / b.Sx;
            double ex = (b.Tx - b.X) * invSx, ey = (b.Ty - b.Y) * b.Sx;
            var length2 = ex * ex + ey * ey;
            return new Shape(b.X, b.Y, invSx, b.Sx, ex, ey, length2 > 1e-6 ? 1 / length2 : 0, b.Ra, b.Rb, 1 / b.Ra, b.Temp,
                b.R * 3.2 + Math.Sqrt(length2));
        }
    }

    // Тот же генератор, что в наброске (mulberry32): одинаковое зерно даёт одинаковую лампу.
    private struct Mulberry(uint seed)
    {
        private uint _state = seed;

        public double Next()
        {
            unchecked
            {
                _state += 0x6D2B79F5;
                var t = _state;
                t = (t ^ (t >> 15)) * (t | 1);
                t ^= t + (t ^ (t >> 7)) * (t | 61);
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }
    }
}
