using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace CommandOrbit.UI;

public sealed class Starfield : FrameworkElement
{
    private static readonly Brush TwinkleBrush = Palette.Frozen(Color.FromArgb(0xE0, 0xFF, 0xFF, 0xFF));
    private static readonly Brush MeteorHead = Palette.Frozen(Color.FromArgb(0xE8, 0xFF, 0xFF, 0xFF));

    private readonly VisualCollection _fx;
    private readonly List<(DrawingVisual Visual, AnimationClock[] Clocks)> _effects = [];
    private readonly Random _rng = new();
    private DispatcherTimer? _timer;
    private DateTime _nextMeteor;

    public static readonly DependencyProperty IsAnimatedProperty = DependencyProperty.Register(
        nameof(IsAnimated), typeof(bool), typeof(Starfield),
        new PropertyMetadata(false, (d, _) => ((Starfield)d).UpdateAnimation()));

    public bool IsAnimated { get => (bool)GetValue(IsAnimatedProperty); set => SetValue(IsAnimatedProperty, value); }

    protected override int VisualChildrenCount => _fx.Count;
    protected override Visual GetVisualChild(int index) => _fx[index];

    private void UpdateAnimation()
    {
        if(IsAnimated && IsVisible)
        {
            if(_timer is null)
            {
                _timer = new DispatcherTimer(DispatcherPriority.Background);
                _timer.Tick += (_, _) => Tick();
            }

            if(!_timer.IsEnabled)
            {
                _nextMeteor = DateTime.UtcNow + TimeSpan.FromSeconds(1.5 + _rng.NextDouble() * 2.5);
                _timer.Interval = TimeSpan.FromSeconds(0.6);
                _timer.Start();
            }
        }
        else
        {
            _timer?.Stop();

            foreach(var e in _effects.ToList()) RemoveEffect(e);
        }
    }

    private void Tick()
    {
        _timer!.Interval = TimeSpan.FromSeconds(1.2 + _rng.NextDouble() * 2.0);

        if(ActualWidth < 120 || ActualHeight < 40 || _effects.Count >= 3) return;

        if(DateTime.UtcNow >= _nextMeteor)
        {
            _nextMeteor = DateTime.UtcNow + TimeSpan.FromSeconds(3 + _rng.NextDouble() * 6);
            LaunchMeteor();
        }
        else if(_rng.NextDouble() < 0.5)
            Twinkle();
    }

    private void Twinkle()
    {
        var duration = TimeSpan.FromSeconds(1.2 + _rng.NextDouble() * 1.2);

        var anim = new DoubleAnimation(0, 0.9, new Duration(duration / 2))
        {
            AutoReverse = true,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };

        Timeline.SetDesiredFrameRate(anim, 20);
        var clock = anim.CreateClock();

        var at = new Point(_rng.NextDouble() * ActualWidth, _rng.NextDouble() * ActualHeight);
        var visual = new DrawingVisual();

        using(var dc = visual.RenderOpen())
        {
            dc.PushOpacity(0, clock);
            dc.DrawEllipse(TwinkleBrush, null, at, 0.95, 0.95);
            dc.Pop();
        }

        AddEffect(visual, [clock]);
    }

    private void LaunchMeteor()
    {
        double w = ActualWidth, h = ActualHeight;

        double angle = (16 + _rng.NextDouble() * 18) * Math.PI / 180;
        double dx = Math.Cos(angle) * (_rng.NextDouble() < 0.5 ? -1 : 1), dy = Math.Sin(angle);
        double length = 55 + _rng.NextDouble() * 45;
        double travel = 170 + _rng.NextDouble() * 170;
        var start = new Point(w * (0.15 + _rng.NextDouble() * 0.7), h * _rng.NextDouble() * 0.45);
        var duration = new Duration(TimeSpan.FromSeconds(0.55 + _rng.NextDouble() * 0.35));

        var tail = new Point(-dx * length, -dy * length);

        var trail = new LinearGradientBrush(Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0xC8, 255, 255, 255), tail, new Point(0, 0))
        {
            MappingMode = BrushMappingMode.Absolute,
        };

        trail.Freeze();
        var pen = new Pen(trail, 1.1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();

        var fade = new DoubleAnimationUsingKeyFrames { Duration = duration };
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0.15)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.9, KeyTime.FromPercent(0.65)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
        var moveX = new DoubleAnimation(start.X, start.X + dx * travel, duration);
        var moveY = new DoubleAnimation(start.Y, start.Y + dy * travel, duration);

        var clocks = new AnimationClock[] { moveX.CreateClock(), moveY.CreateClock(), fade.CreateClock() };
        var move = new TranslateTransform(start.X, start.Y);
        move.ApplyAnimationClock(TranslateTransform.XProperty, clocks[0]);
        move.ApplyAnimationClock(TranslateTransform.YProperty, clocks[1]);

        var visual = new DrawingVisual { Transform = move };

        using(var dc = visual.RenderOpen())
        {
            dc.PushOpacity(0, clocks[2]);
            dc.DrawLine(pen, tail, new Point(0, 0));
            dc.DrawEllipse(MeteorHead, null, new Point(0, 0), 1.1, 1.1);
            dc.Pop();
        }

        AddEffect(visual, clocks);
    }

    private void AddEffect(DrawingVisual visual, AnimationClock[] clocks)
    {
        var effect = (visual, clocks);
        _fx.Add(visual);
        _effects.Add(effect);
        clocks[0].Completed += (_, _) => RemoveEffect(effect);
    }

    private void RemoveEffect((DrawingVisual Visual, AnimationClock[] Clocks) effect)
    {
        if(!_effects.Remove(effect)) return;

        foreach(var c in effect.Clocks) c.Controller?.Remove();

        _fx.Remove(effect.Visual);
    }

    private static readonly Brush[] Shades =
    [
        Palette.Frozen(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
        Palette.Frozen(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)),
        Palette.Frozen(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
        Palette.Frozen(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)),
    ];

    private Drawing? _sky;
    private Size _skySize;

    public static readonly DependencyProperty DensityProperty = DependencyProperty.Register(
        nameof(Density), typeof(double), typeof(Starfield),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((Starfield)d)._sky = null));

    public double Density { get => (double)GetValue(DensityProperty); set => SetValue(DensityProperty, value); }

    public Starfield()
    {
        _fx = new VisualCollection(this);
        IsHitTestVisible = false;
        ClipToBounds = true;
        IsVisibleChanged += (_, _) => UpdateAnimation();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if(ActualWidth <= 0 || ActualHeight <= 0) return;

        if(_sky is null || Math.Abs(ActualWidth - _skySize.Width) > 1 || ActualHeight > _skySize.Height)
            _sky = BuildSky(new Size(ActualWidth, Math.Max(ActualHeight, 800)));

        dc.DrawDrawing(_sky);
    }

    private Drawing BuildSky(Size size)
    {
        _skySize = size;
        var rng = new Random(7);
        int count = (int)(size.Width * size.Height / 7000 * Density);

        var group = new DrawingGroup();

        using(var dc = group.Open())
        {
            for(int i = 0; i < count; i++)
            {
                double roll = rng.NextDouble();
                double r = roll < 0.85 ? 0.55 : roll < 0.97 ? 0.8 : 1.1;
                var brush = Shades[roll < 0.5 ? 0 : roll < 0.8 ? 1 : roll < 0.95 ? 2 : 3];
                dc.DrawEllipse(brush, null, new Point(rng.NextDouble() * size.Width, rng.NextDouble() * size.Height), r, r);
            }
        }

        group.Freeze();
        return group;
    }
}
