using System.Windows;
using System.Windows.Media;

namespace YtmBar.Shell;

/// <summary>
/// Значок Material. Обычно рисуется в своей рамке 960×960. С <see cref="EvenProperty"/> (наследуется от окна) все значки
/// одной высоты по самому рисунку: в рамке у них разные поля, и рядом «открыть» был выше «микса» (макеты 29.12.2026).
/// </summary>
public sealed class Glyph : FrameworkElement
{
    private const double Frame = 960;
    // Высота рисунка в долях размера: при размере 20 рисунок 15.
    private const double EvenShare = 0.75;

    public static readonly DependencyProperty EvenProperty = DependencyProperty.RegisterAttached(
        "Even", typeof(bool), typeof(Glyph), new FrameworkPropertyMetadata(false,
            FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
        nameof(Data), typeof(Geometry), typeof(Glyph), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(Glyph), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
        nameof(Size), typeof(double), typeof(Glyph), new FrameworkPropertyMetadata(20.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static void SetEven(DependencyObject element, bool value) => element.SetValue(EvenProperty, value);
    public static bool GetEven(DependencyObject element) => (bool)element.GetValue(EvenProperty);

    public Geometry? Data
    {
        get => (Geometry?)GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public double Size
    {
        get => (double)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    /// <summary>Во сколько раз уменьшить рисунок с такими границами: высота одна у всех, широкие упираются в размер.</summary>
    public static double EvenScale(Rect bounds, double size) =>
        bounds.IsEmpty || bounds.Height <= 0 || bounds.Width <= 0 ? 0 : Math.Min(size * EvenShare / bounds.Height, size / bounds.Width);

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    protected override void OnRender(DrawingContext dc)
    {
        if (Data is not { } data || Fill is not { } fill)
            return;
        var bounds = data.Bounds;
        var even = GetEven(this);
        var scale = even ? EvenScale(bounds, Size) : Size / Frame;
        if (scale <= 0)
            return;
        var matrix = Matrix.Identity;
        if (even)
        {
            matrix.Translate(-(bounds.X + bounds.Width / 2), -(bounds.Y + bounds.Height / 2));
            matrix.Scale(scale, scale);
            matrix.Translate(RenderSize.Width / 2, RenderSize.Height / 2);
        }
        else
        {
            matrix.Scale(scale, scale);
        }
        dc.PushTransform(new MatrixTransform(matrix));
        dc.DrawGeometry(fill, null, data);
        dc.Pop();
    }
}
