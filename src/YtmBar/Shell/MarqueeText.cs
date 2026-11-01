using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Строка текста. Помещается — стоит на месте; длиннее места — бежит по кругу (<see cref="Marquee"/>), а края мягко гаснут вместо
/// многоточия. Шрифт и цвет наследует от родителя (TextElement.*).
/// </summary>
public sealed class MarqueeText : Panel
{
    private const double FadeDip = 14;
    // Текст движется малыми долями пикселя: шаг в целый пиксель при 30 кадрах дёргался, стоило одному кадру опоздать
    // (просьба владельца 01.11.2026).
    private const int FramesPerSecond = 60;
    private static readonly TimeSpan EdgeFade = TimeSpan.FromMilliseconds(400);

    private readonly TextBlock _first = new();
    private readonly TextBlock _second = new();
    private readonly TranslateTransform _shift = new();
    private readonly GradientStop _leftEdge = new(Colors.Black, 0);
    private readonly GradientStop _rightEdge = new(Colors.Black, 1);
    private readonly LinearGradientBrush _mask;
    private readonly List<(Animatable Target, DependencyProperty Property, AnimationClock Clock)> _motion = [];
    private MarqueePlan? _plan;
    private bool _running;

    public MarqueeText()
    {
        ClipToBounds = true;
        _mask = new LinearGradientBrush(
            [new GradientStop(Colors.Transparent, 0), _leftEdge, _rightEdge, new GradientStop(Colors.Transparent, 1)],
            new Point(0, 0.5), new Point(1, 0.5));
        foreach (var text in new[] { _first, _second })
        {
            text.RenderTransform = _shift;
            Children.Add(text);
        }
    }

    public string Text
    {
        get => _first.Text;
        set
        {
            if (value == _first.Text)
                return;
            _first.Text = value;
            _second.Text = value;
            // Новая песня начинает с начала, даже если ширина совпала.
            _plan = null;
            StartMotion(null, 0);
            InvalidateMeasure();
            InvalidateArrange();
        }
    }

    /// <summary>Бежит, пока играет музыка: в паузе текст стоит в начале и окно не перерисовывается.</summary>
    public bool Running
    {
        get => _running;
        set
        {
            if (value == _running)
                return;
            _running = value;
            if (value)
            {
                foreach (var (_, _, clock) in _motion)
                    clock.Controller!.Resume();
            }
            else if (_plan is not null)
            {
                // Застывшая на полуслове строка плохо читается: на паузе название стоит с начала.
                StartMotion(_plan, ActualWidth);
            }
        }
    }

    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);
        // Инструменты проверки ищут название по имени элемента, а текст отдаёт только сама строка.
        AutomationProperties.SetAutomationId(_first, Name);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var endless = new Size(double.PositiveInfinity, double.PositiveInfinity);
        _first.Measure(endless);
        _second.Measure(endless);
        return new Size(Math.Min(availableSize.Width, _first.DesiredSize.Width), _first.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var width = _first.DesiredSize.Width;
        var plan = Marquee.For(width, finalSize.Width);
        _first.Arrange(new Rect(0, 0, width, finalSize.Height));
        // Вторая копия нужна только бегущей строке; иначе она за краем, где её срезает ClipToBounds.
        _second.Arrange(new Rect(plan?.Distance ?? finalSize.Width + 1, 0, width, finalSize.Height));
        if (plan != _plan)
        {
            _plan = plan;
            StartMotion(plan, finalSize.Width);
        }
        return finalSize;
    }

    private void StartMotion(MarqueePlan? plan, double width)
    {
        StopMotion();
        if (plan is null)
        {
            OpacityMask = null;
            _first.CacheMode = null;
            _second.CacheMode = null;
            return;
        }
        var fade = Math.Min(FadeDip / width, 0.25);
        _rightEdge.Offset = 1 - fade;
        OpacityMask = _mask;
        // Текст снимается в картинку один раз, дальше она только сдвигается: иначе каждый кадр раскладывались бы все буквы.
        _first.CacheMode = new BitmapCache();
        _second.CacheMode = new BitmapCache();

        var shift = Track(plan);
        shift.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(plan.Hold)));
        shift.KeyFrames.Add(new LinearDoubleKeyFrame(-plan.Distance, KeyTime.FromTimeSpan(plan.Total)));
        Play(_shift, TranslateTransform.XProperty, shift);

        // Левый край гаснет только на ходу: на остановке он срезал бы первую букву.
        var edge = Track(plan);
        edge.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(plan.Hold)));
        edge.KeyFrames.Add(new LinearDoubleKeyFrame(fade, KeyTime.FromTimeSpan(plan.Hold + EdgeFade)));
        edge.KeyFrames.Add(new LinearDoubleKeyFrame(fade, KeyTime.FromTimeSpan(plan.Total - EdgeFade)));
        edge.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(plan.Total)));
        Play(_leftEdge, GradientStop.OffsetProperty, edge);
    }

    private static DoubleAnimationUsingKeyFrames Track(MarqueePlan plan)
    {
        var track = new DoubleAnimationUsingKeyFrames { Duration = plan.Total, RepeatBehavior = RepeatBehavior.Forever };
        track.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        Timeline.SetDesiredFrameRate(track, FramesPerSecond);
        return track;
    }

    private void Play(Animatable target, DependencyProperty property, AnimationTimeline animation)
    {
        var clock = animation.CreateClock();
        target.ApplyAnimationClock(property, clock);
        if (!_running)
            clock.Controller!.Pause();
        _motion.Add((target, property, clock));
    }

    /// <summary>Окно закрыто: анимация с бесконечным повтором иначе работала бы и дальше.</summary>
    public void Stop() => StartMotion(null, 0);

    private void StopMotion()
    {
        foreach (var (target, property, _) in _motion)
            target.ApplyAnimationClock(property, null);
        _motion.Clear();
    }
}
