using System.Windows;
using System.Windows.Media;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Ход песни в блоке названия (вариант «Б» макетов 29.12.2026). Под блоком лава — она и есть прогресс: яркий воск заливает
/// низ блока слева направо, остальное дно притенено, под названием затемнение. Лавы нет — тонкая полоска под текстом.
/// Затемнение стоит на месте, доля песни меняет только отдельный слой с линией: окно на панели дорого перерисовывать целиком.
/// Тот же элемент рисует блок в настройках.
/// </summary>
public sealed class SongProgress : FrameworkElement
{
    private const double StripHeight = 2;
    private const double StripHoverHeight = 4;
    private const double StripBottom = 3;
    private const double StripRight = 10;
    private const double PourLift = 2;
    private const double FloorShade = 10;
    // За концом текста подложка плавно сходит на нет: резкий край читался как тёмная плашка.
    private const double ShadeFade = 90;
    // Верх залива из макета: точки кривой для блока шириной 218, высота от низа блока.
    private const double PourWidth = 218;
    private static readonly double[] Pour = [0, 5, 20, 7, 36, 4, 56, 4.5, 76, 5, 96, 6, 116, 4.5, 136, 3, 158, 3.5, 178, 5, 188, 6, 208, 5.5, 218, 4.5];

    public static readonly DependencyProperty FractionProperty = DependencyProperty.Register(
        nameof(Fraction), typeof(double), typeof(SongProgress), new FrameworkPropertyMetadata(0.0, (d, _) => ((SongProgress)d).DrawLine()));

    private readonly DrawingVisual _line = new();
    private Geometry? _pour;
    private Geometry? _crest;
    private LavaColors? _lamp;
    private double _shade;
    private double _floor;
    private double _textRight;
    private double _radius;
    private double _textLeft;
    private Color _ink = Colors.White;
    private bool _hover;

    public SongProgress()
    {
        IsHitTestVisible = false;
        AddVisualChild(_line);
    }

    protected override int VisualChildrenCount => 1;

    protected override Visual GetVisualChild(int index) => _line;

    /// <summary>Какая часть песни прошла, 0..1; её и анимирует виджет.</summary>
    public double Fraction
    {
        get => (double)GetValue(FractionProperty);
        set => SetValue(FractionProperty, value);
    }

    public bool Hover
    {
        get => _hover;
        set
        {
            if (value == _hover)
                return;
            _hover = value;
            InvalidateVisual();
        }
    }

    /// <summary>Ход песни показывает лава, а не полоска.</summary>
    public bool IsLava => _lamp is not null;

    /// <summary>Где кончается самая длинная строка, от левого края блока: дальше подложка не нужна.</summary>
    public double TextRight
    {
        get => _textRight;
        set
        {
            if (Math.Abs(value - _textRight) < 0.5)
                return;
            _textRight = value;
            if (IsLava)
                InvalidateVisual();
        }
    }

    /// <summary>
    /// Поля показанной линии от краёв блока. По ним же стоит зона щелчка: шире линии она отдавала бы за её концом
    /// последнюю секунду, и песня заканчивалась.
    /// </summary>
    public (double Left, double Right) Gaps => IsLava ? (0, 0) : (_textLeft, StripRight);

    /// <summary>Начало и длина показанной линии: по ним считается секунда под курсором.</summary>
    public (double Left, double Width) Line => (Gaps.Left, Math.Max(0, ActualWidth - Gaps.Left - Gaps.Right));

    /// <param name="lamp">Цвета лампы; null — лавы под блоком нет.</param>
    /// <param name="radius">Скругление внутри контура блока.</param>
    /// <param name="textLeft">Где начинается название.</param>
    public void Show(LavaColors? lamp, double lavaOpacity, Color ink, double radius, double textLeft)
    {
        var shade = lamp is { } colors ? WidgetShade.Opacity(colors, lavaOpacity, IsLight(ink)) : 0;
        var look = (lamp, shade, WidgetShade.Floor(lavaOpacity), ink, Math.Max(0, radius), textLeft);
        if (look == (_lamp, _shade, _floor, _ink, _radius, _textLeft))
            return;
        (_lamp, _shade, _floor, _ink, _radius, _textLeft) = look;
        InvalidateVisual();
    }

    // Чёрный текст бывает только на светлой панели.
    private static bool IsLight(Color ink) => ink.R <= 0x80;

    protected override void OnRender(DrawingContext dc)
    {
        _pour = _crest = null;
        if (ActualWidth >= 1 && ActualHeight >= 1 && _lamp is { } lamp)
            RenderShade(dc, lamp);
        DrawLine();
    }

    private void RenderShade(DrawingContext dc, LavaColors lamp)
    {
        var block = new Rect(0, 0, ActualWidth, ActualHeight);
        var tone = WidgetShade.Color(lamp, IsLight(_ink));
        Color Shade(double opacity) => Color.FromArgb((byte)Math.Round(opacity * 255), tone.R, tone.G, tone.B);
        // Место схода считается в точках: у длинного названия он уходит за край блока, и подложка просто не дотягивает до нуля.
        var from = Math.Min(_textRight, ActualWidth);
        dc.DrawRoundedRectangle(Frozen(new LinearGradientBrush(
        [
            new GradientStop(Shade(_shade), 0),
            new GradientStop(Shade(_shade * 0.85), 0.25),
            new GradientStop(Shade(_shade * 0.5), 0.5),
            new GradientStop(Shade(_shade * 0.15), 0.75),
            new GradientStop(Shade(0), 1),
        ], new Point(from, 0), new Point(from + ShadeFade, 0)) { MappingMode = BrushMappingMode.Absolute }), null, block, _radius, _radius);
        dc.DrawRoundedRectangle(Frozen(new LinearGradientBrush(
            [new GradientStop(Shade(0), 1 - FloorShade / ActualHeight), new GradientStop(Shade(_floor), 1)], new Point(0, 0), new Point(0, 1))), null, block, _radius, _radius);
    }

    private void DrawLine()
    {
        using var dc = _line.RenderOpen();
        if (ActualWidth < 1 || ActualHeight < 1)
            return;
        if (_lamp is { Wax: var wax })
            DrawPour(dc, Color.FromRgb(wax.R, wax.G, wax.B));
        else
            DrawStrip(dc);
    }

    private void DrawStrip(DrawingContext dc)
    {
        var (left, width) = Line;
        if (width <= 0)
            return;
        var height = _hover ? StripHoverHeight : StripHeight;
        var track = new Rect(left, ActualHeight - StripBottom - StripHeight / 2 - height / 2, width, height);
        dc.DrawRoundedRectangle(Ink(0x47), null, track, height / 2, height / 2);
        var played = width * Math.Clamp(Fraction, 0, 1);
        if (played > 0)
            dc.DrawRoundedRectangle(Ink(0xFF), null, track with { Width = played }, height / 2, height / 2);
    }

    private void DrawPour(DrawingContext dc, Color wax)
    {
        var played = ActualWidth * Math.Clamp(Fraction, 0, 1);
        if (played <= 0)
            return;
        if (_pour is null)
        {
            // Углы блока срезаны заранее, в самой фигуре: скруглённая обрезка стоила бы на каждом кадре лавы.
            var block = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight), _radius, _radius);
            var lift = _hover ? PourLift : 0;
            _pour = Frozen(Geometry.Combine(PourShape(lift, closed: true), block, GeometryCombineMode.Intersect, null));
            _crest = Frozen(Geometry.Combine(PourShape(lift, closed: false).GetWidenedPathGeometry(new Pen(Brushes.Black, 1)), block, GeometryCombineMode.Intersect, null));
        }
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, played, ActualHeight)));
        dc.DrawGeometry(Frozen(new SolidColorBrush(wax)), null, _pour);
        dc.DrawGeometry(Ink(0xE6), null, _crest);
        dc.Pop();
    }

    private StreamGeometry PourShape(double lift, bool closed)
    {
        Point At(int i) => new(Pour[i] / PourWidth * ActualWidth, ActualHeight - Pour[i + 1] - lift);
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(At(0), closed, closed);
            for (var i = 2; i + 5 < Pour.Length; i += 6)
                g.BezierTo(At(i), At(i + 2), At(i + 4), isStroked: true, isSmoothJoin: true);
            if (closed)
            {
                g.LineTo(new Point(ActualWidth, ActualHeight), false, false);
                g.LineTo(new Point(0, ActualHeight), false, false);
            }
        }
        shape.Freeze();
        return shape;
    }

    private SolidColorBrush Ink(byte alpha) => Frozen(new SolidColorBrush(Color.FromArgb(alpha, _ink.R, _ink.G, _ink.B)));

    private static T Frozen<T>(T value) where T : Freezable
    {
        value.Freeze();
        return value;
    }
}
