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
    // Затемнение ровное на этой доле ширины, дальше сходит на нет: справа лава видна.
    // Кончается там, где бегущая строка уже гаснет сама (MarqueeText).
    public const double ShadeSolid = 0.9;
    // Верх залива из макета: точки кривой для блока шириной 218, высота от низа блока.
    private const double PourWidth = 218;
    private static readonly double[] Pour = [0, 5, 20, 7, 36, 4, 56, 4.5, 76, 5, 96, 6, 116, 4.5, 136, 3, 158, 3.5, 178, 5, 188, 6, 208, 5.5, 218, 4.5];

    public static readonly DependencyProperty FractionProperty = DependencyProperty.Register(
        nameof(Fraction), typeof(double), typeof(SongProgress), new FrameworkPropertyMetadata(0.0, (d, _) => ((SongProgress)d).DrawLine()));

    private readonly DrawingVisual _line = new();
    private Geometry? _pour;
    private Geometry? _crest;
    private Rgb? _wax;
    private double _shade;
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
    public bool IsLava => _wax is not null;

    /// <summary>
    /// Поля показанной линии от краёв блока. По ним же стоит зона щелчка: шире линии она отдавала бы за её концом
    /// последнюю секунду, и песня заканчивалась.
    /// </summary>
    public (double Left, double Right) Gaps => IsLava ? (0, 0) : (_textLeft, StripRight);

    /// <summary>Начало и длина показанной линии: по ним считается секунда под курсором.</summary>
    public (double Left, double Width) Line => (Gaps.Left, Math.Max(0, ActualWidth - Gaps.Left - Gaps.Right));

    /// <param name="wax">Цвет воска; null — лавы под блоком нет.</param>
    /// <param name="radius">Скругление внутри контура блока.</param>
    /// <param name="textLeft">Где начинается название.</param>
    public void Show(Rgb? wax, double lavaOpacity, Color ink, double radius, double textLeft)
    {
        var look = (wax, WidgetShade.Opacity(lavaOpacity), ink, Math.Max(0, radius), textLeft);
        if (look == (_wax, _shade, _ink, _radius, _textLeft))
            return;
        (_wax, _shade, _ink, _radius, _textLeft) = look;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        _pour = _crest = null;
        if (ActualWidth >= 1 && ActualHeight >= 1 && IsLava)
            RenderShade(dc);
        DrawLine();
    }

    // Затемнение противоположно тексту: под белым чёрное, под чёрным белое.
    private void RenderShade(DrawingContext dc)
    {
        var block = new Rect(0, 0, ActualWidth, ActualHeight);
        var under = _ink.R > 0x80 ? Colors.Black : Colors.White;
        var solid = Color.FromArgb((byte)Math.Round(_shade * 255), under.R, under.G, under.B);
        var clear = Color.FromArgb(0, under.R, under.G, under.B);
        dc.DrawRoundedRectangle(Frozen(new LinearGradientBrush(
            [new GradientStop(solid, 0), new GradientStop(solid, ShadeSolid), new GradientStop(clear, 1)], new Point(0, 0), new Point(1, 0))), null, block, _radius, _radius);
        dc.DrawRoundedRectangle(Frozen(new LinearGradientBrush(
            [new GradientStop(clear, 1 - FloorShade / ActualHeight), new GradientStop(solid, 1)], new Point(0, 0), new Point(0, 1))), null, block, _radius, _radius);
    }

    private void DrawLine()
    {
        using var dc = _line.RenderOpen();
        if (ActualWidth < 1 || ActualHeight < 1)
            return;
        if (_wax is { } wax)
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
