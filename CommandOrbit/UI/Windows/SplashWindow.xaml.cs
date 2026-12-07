using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using CommandOrbit.Core;

namespace CommandOrbit.UI;

public partial class SplashWindow : Window
{
    private const int MaxRows = 5;
    private static readonly Duration Quick = new(TimeSpan.FromMilliseconds(220));

    private readonly int _total;
    private int _done;
    private Ellipse? _dot;
    private TextBlock? _label;
    private TextBlock? _detail;

    public SplashWindow(int totalSteps)
    {
        _total = Math.Max(1, totalSteps);
        InitializeComponent();
        NativeChrome.Apply(this, resizable: false);
        ScreenFit.FitOnOpen(this);

        var s = App.Settings;
        Stars.Visibility = s.ShowStarfield ? Visibility.Visible : Visibility.Collapsed;
        Stars.IsAnimated = s.ShowStarfield && s.ExtraAnimations;
        VersionText.Text = "v" + AppInfo.Version;
        Glyph.Busy = true;
    }

    public void Begin(string text)
    {
        if(Steps.Children.Count >= MaxRows) Steps.Children.RemoveAt(0);

        _dot = new Ellipse { Width = 6, Height = 6, Fill = Res("AccentBrush"), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        _label = new TextBlock { Text = text, FontSize = 12.5, Foreground = Res("TextBrush"), TextTrimming = TextTrimming.CharacterEllipsis };
        _detail = new TextBlock { FontSize = 12, Foreground = Res("TextFaintBrush"), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(_dot, Dock.Left);
        DockPanel.SetDock(_detail, Dock.Right);

        var move = new TranslateTransform(0, 0);
        var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3), RenderTransform = move };
        row.Children.Add(_dot);
        row.Children.Add(_detail);
        row.Children.Add(_label);
        Steps.Children.Add(row);

        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        row.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Quick) { FillBehavior = FillBehavior.Stop });
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, Quick) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
    }

    public void Complete(string? detail = null, bool warning = false)
    {
        if(_dot is null || _label is null || _detail is null) return;

        _dot.Fill = Res(warning ? "WarningBrush" : "SuccessBrush");
        _label.Foreground = Res("TextDimBrush");
        _detail.Text = detail ?? "";

        if(warning) _detail.Foreground = Res("WarningBrush");

        _done = Math.Min(_total, _done + 1);
        AnimateBar((double)_done / _total);
    }

    public async Task FinishAsync()
    {
        Subtitle.Text = "Ready";
        Glyph.Busy = false;
        AnimateBar(1);
        await Task.Delay(320);

        var faded = new TaskCompletionSource();
        var fade = new DoubleAnimation(1, 0, new Duration(TimeSpan.FromMilliseconds(180)));
        fade.Completed += (_, _) => faded.TrySetResult();
        Root.BeginAnimation(OpacityProperty, fade);
        await Task.WhenAny(faded.Task, Task.Delay(600));
        Close();
    }

    private void AnimateBar(double fraction)
    {
        double target = Track.ActualWidth * fraction;

        if(target <= 0) return;

        double from = Bar.ActualWidth;
        Bar.Width = target;

        Bar.BeginAnimation(WidthProperty, new DoubleAnimation(from, target, new Duration(TimeSpan.FromMilliseconds(260)))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop,
        });
    }

    private Brush Res(string key) => (Brush)FindResource(key);
}
