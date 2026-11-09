using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace YtmBar.Shell;

/// <summary>
/// Один ряд всплывающего плеера (конструктор «ряды и ячейки»): части по порядку слева направо. Обычные части берут свой размер,
/// растягиваемые (<see cref="StretchProperty"/>: название, перемотка, фильтры, растяжка) делят остаток поровну. Нечему
/// растянуться — ряд стоит по центру. Части с <see cref="InPillProperty"/> стоят на общей «таблетке» (кнопки вокруг «играть»).
/// Тот же ряд рисует и редактор во вкладке настроек, поэтому рисунок совпадает с настоящим плеером.
/// </summary>
public sealed class RowPanel : Panel
{
    private const double PillPadX = 4;
    private const double PillPadY = 2;

    public static readonly DependencyProperty StretchProperty = DependencyProperty.RegisterAttached(
        "Stretch", typeof(bool), typeof(RowPanel), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    public static readonly DependencyProperty InPillProperty = DependencyProperty.RegisterAttached(
        "InPill", typeof(bool), typeof(RowPanel), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    public static readonly DependencyProperty PillBrushProperty = DependencyProperty.Register(
        nameof(PillBrush), typeof(Brush), typeof(RowPanel), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static void SetStretch(UIElement element, bool value) => element.SetValue(StretchProperty, value);
    public static bool GetStretch(UIElement element) => (bool)element.GetValue(StretchProperty);
    public static void SetInPill(UIElement element, bool value) => element.SetValue(InPillProperty, value);
    public static bool GetInPill(UIElement element) => (bool)element.GetValue(InPillProperty);

    public Brush? PillBrush
    {
        get => (Brush?)GetValue(PillBrushProperty);
        set => SetValue(PillBrushProperty, value);
    }

    private IEnumerable<UIElement> Shown => InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed);

    protected override Size MeasureOverride(Size available)
    {
        double fixedWidth = PillExtra(), height = 0;
        var stretch = new List<UIElement>();
        foreach (var child in InternalChildren.Cast<UIElement>())
        {
            if (GetStretch(child) && child.Visibility != Visibility.Collapsed)
            {
                stretch.Add(child);
                continue;
            }
            child.Measure(new Size(double.PositiveInfinity, available.Height));
            fixedWidth += child.DesiredSize.Width;
            height = Math.Max(height, child.DesiredSize.Height);
        }
        var share = double.IsInfinity(available.Width) || stretch.Count == 0
            ? double.PositiveInfinity
            : Math.Max(0, available.Width - fixedWidth) / stretch.Count;
        var stretchWidth = 0.0;
        foreach (var child in stretch)
        {
            child.Measure(new Size(share, available.Height));
            stretchWidth += child.DesiredSize.Width;
            height = Math.Max(height, child.DesiredSize.Height);
        }
        var width = stretch.Count > 0 && !double.IsInfinity(available.Width) ? available.Width : fixedWidth + stretchWidth;
        return new Size(width, height + (HasPill ? PillPadY * 2 : 0));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var children = Shown.ToList();
        var fixedWidth = PillExtra() + children.Where(c => !GetStretch(c)).Sum(c => c.DesiredSize.Width);
        var stretchCount = children.Count(GetStretch);
        var share = stretchCount > 0 ? Math.Max(0, final.Width - fixedWidth) / stretchCount : 0;
        var x = stretchCount > 0 ? 0 : Math.Max(0, (final.Width - fixedWidth) / 2);
        var wasInPill = false;
        foreach (var child in children)
        {
            var inPill = GetInPill(child);
            if (inPill && !wasInPill)
                x += PillPadX;
            if (!inPill && wasInPill)
                x += PillPadX;
            wasInPill = inPill;
            var width = GetStretch(child) ? share : child.DesiredSize.Width;
            var childHeight = Math.Min(child.DesiredSize.Height, final.Height);
            child.Arrange(new Rect(x, (final.Height - childHeight) / 2, width, childHeight));
            x += width;
        }
        InvalidateVisual();
        return final;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (PillBrush is not { } brush)
            return;
        var pill = Shown.Where(GetInPill).Select(c => LayoutInformation.GetLayoutSlot((FrameworkElement)c)).ToList();
        if (pill.Count == 0)
            return;
        var rect = new Rect(pill.Min(r => r.Left) - PillPadX, 0, pill.Max(r => r.Right) - pill.Min(r => r.Left) + PillPadX * 2, RenderSize.Height);
        var radius = rect.Height / 2;
        dc.DrawRoundedRectangle(brush, null, rect, radius, radius);
    }

    private bool HasPill => Shown.Any(GetInPill);

    // Отступы «таблетки» по бокам: она шире своих кнопок.
    private double PillExtra() => HasPill ? PillPadX * 2 : 0;
}
