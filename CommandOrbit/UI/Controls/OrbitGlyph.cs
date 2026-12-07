using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace CommandOrbit.UI;

public sealed class OrbitGlyph : FrameworkElement
{
    private static readonly Pen Ring = MakePen(Color.FromArgb(0x50, 0xE4, 0xE6, 0xEB), 1.1);
    private static readonly Brush Ink = Palette.Frozen(Color.FromRgb(0xE4, 0xE6, 0xEB));

    private readonly RotateTransform _spin = new();
    private AnimationClock? _clock;

    public static readonly DependencyProperty IsAnimatedProperty = DependencyProperty.Register(
        nameof(IsAnimated), typeof(bool), typeof(OrbitGlyph), new PropertyMetadata(true));

    public bool IsAnimated { get => (bool)GetValue(IsAnimatedProperty); set => SetValue(IsAnimatedProperty, value); }

    private bool _busy;

    public OrbitGlyph()
    {
        Width = Height = 24;
        IsHitTestVisible = false;
        IsVisibleChanged += (_, _) => UpdateClock();

        Unloaded += (_, _) =>
        {
            _clock?.Controller?.Remove();
            _clock = null;
        };
    }

    public bool Busy
    {
        get => _busy;
        set
        {
            _busy = value;

            if(_clock?.Controller is { } c) c.SpeedRatio = value ? 8 : 1;
        }
    }

    private void UpdateClock()
    {
        if(!IsAnimated) return;

        if(_clock is null && IsVisible)
        {
            var anim = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(9)) { RepeatBehavior = RepeatBehavior.Forever };
            Timeline.SetDesiredFrameRate(anim, 30);
            _clock = anim.CreateClock();
            _spin.ApplyAnimationClock(RotateTransform.AngleProperty, _clock);

            if(_busy && _clock.Controller is { } c) c.SpeedRatio = 8;
        }

        if(_clock?.Controller is not { } controller) return;

        if(IsVisible) controller.Resume();
        else controller.Pause();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        double r = Math.Min(ActualWidth, ActualHeight) / 2 - 2.5;
        _spin.CenterX = c.X;
        _spin.CenterY = c.Y;

        double k = Math.Max(1, Math.Min(ActualWidth, ActualHeight) / 24);

        dc.DrawEllipse(null, Ring, c, r, r);
        dc.DrawEllipse(Ink, null, c, 3 * k, 3 * k);
        dc.PushTransform(_spin);
        dc.DrawEllipse(Ink, null, new Point(c.X + r * 0.7071, c.Y - r * 0.7071), 2.2 * k, 2.2 * k);
        dc.Pop();
    }

    private static Pen MakePen(Color color, double thickness)
    {
        var p = new Pen(Palette.Frozen(color), thickness);
        p.Freeze();
        return p;
    }
}
