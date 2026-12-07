using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;

namespace CommandOrbit.UI;

internal sealed class SmoothCaret : FrameworkElement
{
    private static readonly Duration BlinkFade = new(TimeSpan.FromMilliseconds(160));
    private static readonly IEasingFunction Ease = Freeze(new QuadraticEase { EasingMode = EasingMode.EaseOut });

    private readonly TextArea _area;
    private readonly Brush _brush;
    private readonly TranslateTransform _move = new();
    private readonly DispatcherTimer _blink;
    private Point _target = new(double.NaN, double.NaN);
    private Size _size;
    private bool _queued;

    public SmoothCaret(TextArea area, Brush brush)
    {
        _area = area;
        _brush = brush;
        IsHitTestVisible = false;
        RenderTransform = _move;
        Visibility = Visibility.Hidden;

        _blink = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(530) };
        _blink.Tick += (_, _) => Fade(Opacity > 0 ? 0 : 1);

        area.Caret.CaretBrush = Brushes.Transparent;
        area.Caret.PositionChanged += (_, _) => Queue();
        area.TextView.ScrollOffsetChanged += (_, _) => Update(animate: false);
        area.TextView.VisualLinesChanged += (_, _) => Queue();
        area.IsKeyboardFocusWithinChanged += (_, _) => Update(animate: false);
        Unloaded += (_, _) => _blink.Stop();
        area.TextView.InsertLayer(this, KnownLayer.Caret, LayerInsertionPosition.Above);
    }

    public void Jump()
    {
        _target = new Point(double.NaN, double.NaN);
        Queue();
    }

    private void Queue()
    {
        if(_queued) return;

        _queued = true;

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            _queued = false;
            Update(animate: true);
        });
    }

    private void Update(bool animate)
    {
        if(!_area.IsKeyboardFocusWithin)
        {
            _blink.Stop();
            Visibility = Visibility.Hidden;
            return;
        }

        if(!_area.TextView.VisualLinesValid) return;

        Rect r;

        try { r = _area.Caret.CalculateCaretRectangle(); }
        catch(InvalidOperationException) { return; }

        if(r.IsEmpty) return;

        var scroll = _area.TextView.ScrollOffset;
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var p = new Point(Snap(r.X - scroll.X, scale), Snap(r.Y - scroll.Y, scale));
        var size = new Size(Snap(Math.Max(1.5, r.Width), scale), Snap(r.Height, scale));

        if(size != _size)
        {
            _size = size;
            InvalidateVisual();
        }

        bool wasHidden = Visibility != Visibility.Visible;
        Visibility = Visibility.Visible;
        BeginAnimation(OpacityProperty, null);
        Opacity = 1;
        _blink.Stop();
        _blink.Start();

        if(p == _target) return;

        bool glide = animate && !wasHidden && !double.IsNaN(_target.X);
        _target = p;

        double fromX = _move.X, fromY = _move.Y;
        _move.BeginAnimation(TranslateTransform.XProperty, null);
        _move.BeginAnimation(TranslateTransform.YProperty, null);
        _move.X = p.X;
        _move.Y = p.Y;

        if(!glide) return;

        double distance = Math.Sqrt((p.X - fromX) * (p.X - fromX) + (p.Y - fromY) * (p.Y - fromY));
        var glideTime = new Duration(TimeSpan.FromMilliseconds(Math.Clamp(60 + distance * 0.35, 60, 170)));

        _move.BeginAnimation(TranslateTransform.XProperty, new PixelGlide(fromX, p.X, scale, 0, glideTime));
        _move.BeginAnimation(TranslateTransform.YProperty, new PixelGlide(fromY, p.Y, scale, r.Height, glideTime));
    }

    private static double Snap(double v, double scale) => Math.Round(v * scale) / scale;

    private sealed class PixelGlide : DoubleAnimationBase
    {
        private static readonly DependencyProperty FromProperty = Register("From");
        private static readonly DependencyProperty ToProperty = Register("To");
        private static readonly DependencyProperty ScaleProperty = Register("Scale");
        private static readonly DependencyProperty StepProperty = Register("Step");

        public PixelGlide() { }

        public PixelGlide(double from, double to, double scale, double step, Duration duration)
        {
            SetValue(FromProperty, from);
            SetValue(ToProperty, to);
            SetValue(ScaleProperty, scale);
            SetValue(StepProperty, step);
            Duration = duration;
            FillBehavior = FillBehavior.Stop;
        }

        protected override double GetCurrentValueCore(double origin, double destination, AnimationClock clock)
        {
            double from = (double)GetValue(FromProperty), to = (double)GetValue(ToProperty);
            double t = Ease.Ease(clock.CurrentProgress ?? 1);
            double moved = (to - from) * t, step = (double)GetValue(StepProperty);

            if(step > 0) moved = Math.Round(moved / step) * step;

            return Snap(from + moved, (double)GetValue(ScaleProperty));
        }

        protected override Freezable CreateInstanceCore() => new PixelGlide();

        private static DependencyProperty Register(string name) =>
            DependencyProperty.Register(name, typeof(double), typeof(PixelGlide), new PropertyMetadata(1.0));
    }

    private void Fade(double to)
    {
        double from = Opacity;
        Opacity = to;
        BeginAnimation(OpacityProperty, new DoubleAnimation(from, to, BlinkFade) { FillBehavior = FillBehavior.Stop });
    }

    protected override void OnRender(DrawingContext dc)
    {
        if(_size.Height > 0) dc.DrawRectangle(_brush, null, new Rect(new Point(0, 0), _size));
    }

    private static IEasingFunction Freeze(QuadraticEase ease)
    {
        ease.Freeze();
        return ease;
    }
}
