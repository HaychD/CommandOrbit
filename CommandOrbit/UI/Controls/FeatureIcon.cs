using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace CommandOrbit.UI;

public sealed class FeatureIcon : FrameworkElement
{
    private static readonly Typeface Face = new(new FontFamily("Segoe UI Variable Text, Segoe UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    public static readonly DependencyProperty ImageProperty = DependencyProperty.Register(
        nameof(Image), typeof(ImageSource), typeof(FeatureIcon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SeedProperty = DependencyProperty.Register(
        nameof(Seed), typeof(string), typeof(FeatureIcon),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(FeatureIcon),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public ImageSource? Image { get => (ImageSource?)GetValue(ImageProperty); set => SetValue(ImageProperty, value); }
    public string Seed { get => (string)GetValue(SeedProperty); set => SetValue(SeedProperty, value); }
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);

        if(size <= 0) return;

        var rect = new Rect((ActualWidth - size) / 2, (ActualHeight - size) / 2, size, size);
        double radius = size * 0.24;

        if(Image is not null)
        {
            dc.PushClip(new RectangleGeometry(rect, radius, radius));
            dc.DrawImage(Image, rect);
            dc.Pop();
            return;
        }

        int i = Palette.IndexFor(Seed);
        var inset = new Rect(rect.X + 0.5, rect.Y + 0.5, rect.Width - 1, rect.Height - 1);
        dc.DrawRoundedRectangle(Palette.Fill[i], Palette.Outline[i], inset, radius, radius);

        string initial = string.IsNullOrWhiteSpace(Label) ? "" : Label.TrimStart()[..1].ToUpperInvariant();

        if(initial.Length == 0) return;

        var text = new FormattedText(initial, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face,
            size * 0.42, Palette.Ink[i], VisualTreeHelper.GetDpi(this).PixelsPerDip);

        dc.DrawText(text, new Point(rect.X + (size - text.Width) / 2, rect.Y + (size - text.Height) / 2));
    }
}
