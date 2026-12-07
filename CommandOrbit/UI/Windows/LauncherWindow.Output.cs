using System.Windows;
using System.Windows.Media;

namespace CommandOrbit.UI;

public partial class LauncherWindow
{
    private void ShowOutput(string title, string text, bool error = false)
    {
        ClearImage();
        OutputTitle.Text = title;
        OutputTitle.Foreground = (Brush)FindResource(error ? "DangerBrush" : "TextDimBrush");
        OutputText.Text = text;
        OutputText.Visibility = Visibility.Visible;
        CopyOutputButton.ToolTip = "Copy";
        OutputPanel.Visibility = Visibility.Visible;
        Divider.Visibility = Visibility.Visible;
        FitHeights();
    }

    private void ShowImageOutput(DecodedImage image, string title)
    {
        OutputTitle.Text = title;
        OutputTitle.Foreground = (Brush)FindResource("TextDimBrush");
        OutputText.Text = "";
        OutputText.Visibility = Visibility.Collapsed;
        CopyOutputButton.ToolTip = "Copy image";

        var dpi = VisualTreeHelper.GetDpi(this);
        double width = image.Width / dpi.DpiScaleX, height = image.Height / dpi.DpiScaleY;
        double maxWidth = OutputPanel.ActualWidth > 0 ? OutputPanel.ActualWidth - 32 : Width - 72;
        double scale = Math.Min(1, Math.Min(maxWidth / width, _outputMax / height));
        OutputImage.Width = Math.Max(1, Math.Round(width * scale));
        OutputImage.Height = Math.Max(1, Math.Round(height * scale));
        OutputImage.Source = image.Preview;
        OutputImageFrame.Visibility = Visibility.Visible;
        _outputImage = image;

        OutputPanel.Visibility = Visibility.Visible;
        Divider.Visibility = Visibility.Visible;
        FitHeights();
    }

    private DecodedImage? _outputImage;

    private void ClearImage()
    {
        if(_outputImage is null) return;

        _outputImage = null;
        OutputImage.Source = null;
        OutputImageFrame.Visibility = Visibility.Collapsed;
    }

    private void HideOutput()
    {
        OutputPanel.Visibility = Visibility.Collapsed;
        FitHeights();
        ClearImage();
    }

    private void CloseOutput_Click(object sender, RoutedEventArgs e)
    {
        HideOutput();
        SearchBox.Focus();
    }

    private void CopyOutput_Click(object sender, RoutedEventArgs e)
    {
        if(_outputImage is { } image)
        {
            bool ok = ImageData.TryCreateClipboardData(image.Data) is { } data && TrySetClipboard(data);
            SetStatus(ok ? "Image copied to clipboard." : "Couldn't copy the image.", error: !ok);
        }
        else
        {
            TrySetClipboard(OutputText.Text);
            SetStatus("Copied to clipboard.");
        }

        SearchBox.Focus();
    }

    private void SetStatus(string text, bool error = false, bool warn = false, bool notice = false)
    {
        StatusText.Text = text;
        StatusText.Foreground = (Brush)FindResource(error ? "DangerBrush" : warn ? "WarningBrush" : notice ? "TextBrush" : "TextDimBrush");
    }
}
