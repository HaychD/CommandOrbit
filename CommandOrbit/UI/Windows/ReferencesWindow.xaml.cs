using System.Net.Http;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using CommandOrbit.Core;
using Microsoft.Win32;

namespace CommandOrbit.UI;

public partial class ReferencesWindow : Window
{
    private readonly List<string> _references;
    private readonly string? _featureFolder;
    private CancellationTokenSource? _work;
    private bool _downloading;

    public sealed record Row(string Reference, string Label, string Detail);

    public ReferencesWindow(IEnumerable<string> references, string? featureFolder)
    {
        _references = [.. references];
        _featureFolder = featureFolder;
        InitializeComponent();
        NativeChrome.Apply(this, resizable: true);
        ScreenFit.FitOnOpen(this);
        Stars.Visibility = App.Settings.ShowStarfield ? Visibility.Visible : Visibility.Collapsed;
        Stars.IsAnimated = App.Settings.ShowStarfield && App.Settings.ExtraAnimations;
        Refresh();
        SetStatus("Press Enter to search nuget.org.", "TextFaintBrush");
        Loaded += (_, _) => SearchBox.Focus();
        Closed += (_, _) =>
        {
            _work?.Cancel();
            SpinnerAngle.BeginAnimation(RotateTransform.AngleProperty, null);
        };
    }

    public IReadOnlyList<string> References => _references;

    private void Refresh()
    {
        CurrentList.ItemsSource = _references.Select(r =>
        {
            if(FeatureReferences.TryParseNuGet(r, out _, out _))
                return new Row(r, FeatureReferences.Display(r), "NuGet package");

            string full = FeatureReferences.FullPath(r, _featureFolder);
            return new Row(r, FeatureReferences.Display(r), File.Exists(full) ? r : "missing: " + r);
        }).ToList();

        EmptyText.Visibility = _references.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Add(string reference)
    {
        if(FeatureReferences.TryParseNuGet(reference, out var id, out _))
            _references.RemoveAll(r => FeatureReferences.TryParseNuGet(r, out var other, out _) && other.Equals(id, StringComparison.OrdinalIgnoreCase));
        else
        {
            _references.RemoveAll(r => !FeatureReferences.TryParseNuGet(r, out _, out _)
                                       && Path.GetFileName(r).Equals(Path.GetFileName(reference), StringComparison.OrdinalIgnoreCase));
        }

        _references.Add(reference);
        Refresh();
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if((sender as FrameworkElement)?.DataContext is not Row row) return;

        _references.Remove(row.Reference);
        Refresh();
        SetStatus($"Removed {row.Label}.", "TextFaintBrush");
    }

    private void AddFile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Choose a .NET DLL", Filter = ".NET assemblies|*.dll", Multiselect = true };

        if(dialog.ShowDialog(this) != true) return;

        foreach(var file in dialog.FileNames)
        {
            if(!IsManagedAssembly(file))
            {
                SetStatus($"{Path.GetFileName(file)} isn't a .NET assembly.", "DangerBrush");
                return;
            }

            Add(file);
        }

        SetStatus(dialog.FileNames.Length == 1 ? $"Added {Path.GetFileName(dialog.FileName)}." : $"Added {dialog.FileNames.Length} files.", "SuccessBrush");
    }

    private static bool IsManagedAssembly(string path)
    {
        try
        {
            System.Reflection.AssemblyName.GetAssemblyName(path);
            return true;
        }
        catch(Exception ex) when(ex is BadImageFormatException or IOException)
        {
            return false;
        }
    }

    private void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if(e.Key != Key.Enter) return;

        e.Handled = true;
        Search_Click(sender, e);
    }

    private async void Search_Click(object sender, RoutedEventArgs e)
    {
        string query = SearchBox.Text.Trim();

        if(query.Length == 0) return;

        var ct = Restart();
        SetStatus("Searching…", "TextDimBrush");

        try
        {
            var results = await NuGetClient.SearchAsync(query, ct);

            if(ct.IsCancellationRequested) return;

            ResultsList.ItemsSource = results;

            if(results.Count > 0) ResultsList.ScrollIntoView(results[0]);

            SetStatus(results.Count == 0 ? "No packages found." : $"{results.Count} packages. Add one to use it.", "TextFaintBrush");
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested) { }
        catch(Exception ex)
        {
            AppPaths.Log(ex, "NuGet search");

            SetStatus(ex switch
            {
                OperationCanceledException => "nuget.org didn't respond in time. Try again.",
                HttpRequestException => "Couldn't reach nuget.org. Check your connection.",
                _ => "nuget.org sent a response CommandOrbit couldn't read. Try again later.",
            }, "DangerBrush");
        }
    }

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        if((sender as FrameworkElement)?.DataContext is not PackageInfo package) return;

        var ct = Restart();
        SetBusy(true, package.Id);

        try
        {
            var progress = new Progress<InstallProgress>(ShowProgress);
            string reference = await Task.Run(() => NuGetClient.InstallAsync(package.Id, package.Version, progress, ct), ct);
            var resolved = FeatureReferences.Resolve([reference], null);
            Add(reference);

            SetStatus(resolved.Dlls.Count == 0
                ? $"Added {package.Id}, but it has no DLLs for {AppInfo.Runtime}."
                : $"Added {package.Id} ({resolved.Dlls.Count} DLL{(resolved.Dlls.Count == 1 ? "" : "s")}).",
                resolved.Dlls.Count == 0 ? "WarningBrush" : "SuccessBrush");
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested)
        {
            SetStatus($"Cancelled adding {package.Id}.", "TextFaintBrush");
        }
        catch(Exception ex)
        {
            AppPaths.Log(ex, $"NuGet install {package.Id}");

            SetStatus(ex switch
            {
                OperationCanceledException => "nuget.org didn't respond in time. Try again.",
                HttpRequestException => "Download failed. Check your connection.",
                _ => ex.Message,
            }, "DangerBrush");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy, string package = "")
    {
        _downloading = busy;
        var fade = new DoubleAnimation(busy ? 1 : 0, TimeSpan.FromMilliseconds(busy ? 140 : 110)) { EasingFunction = new QuadraticEase() };

        if(!busy)
        {
            fade.Completed += (_, _) =>
            {
                if(BusyOverlay.Opacity > 0) return;

                BusyOverlay.Visibility = Visibility.Collapsed;
                SpinnerAngle.BeginAnimation(RotateTransform.AngleProperty, null);
            };

            BusyOverlay.BeginAnimation(OpacityProperty, fade);
            SearchBox.Focus();
            return;
        }

        BusyTitle.Text = $"Downloading {package}";
        BusyDetail.Text = "Connecting to nuget.org…";
        BusyCount.Text = "Reading the package's dependencies";
        BusyOverlay.Visibility = Visibility.Visible;
        BusyOverlay.BeginAnimation(OpacityProperty, fade);

        var spin = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever };
        Timeline.SetDesiredFrameRate(spin, 60);
        SpinnerAngle.BeginAnimation(RotateTransform.AngleProperty, spin);
        CancelDownloadButton.Focus();
    }

    private void ShowProgress(InstallProgress p)
    {
        BusyDetail.Text = $"{p.Id} {p.Version}";
        BusyCount.Text = p.Queued == 0 ? $"Package {p.Done + 1}" : $"Package {p.Done + 1}, {p.Queued} more queued";
    }

    private void CancelDownload_Click(object sender, RoutedEventArgs e) => _work?.Cancel();

    private CancellationToken Restart()
    {
        _work?.Cancel();
        _work = new CancellationTokenSource();
        return _work.Token;
    }

    private void Done_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if(e.Key == Key.Tab && _downloading) e.Handled = true;

        if(e.Key != Key.Escape) return;

        e.Handled = true;

        if(_downloading) _work?.Cancel();
        else DialogResult = false;
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if(e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void SetStatus(string text, string brushKey)
    {
        StatusText.Text = text;
        var brush = (Brush)FindResource(brushKey);
        StatusDot.Fill = brush;
        StatusText.Foreground = brushKey == "TextFaintBrush" ? (Brush)FindResource("TextDimBrush") : brush;
    }
}
