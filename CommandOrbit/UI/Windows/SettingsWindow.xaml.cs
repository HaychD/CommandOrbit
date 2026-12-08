using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using CommandOrbit.Core;

namespace CommandOrbit.UI;

public partial class SettingsWindow : Window
{
    private HotkeyGesture _hotkey;

    public SettingsWindow()
    {
        InitializeComponent();
        NativeChrome.Apply(this, resizable: false);

        var s = App.Settings;

        if(!HotkeyGesture.TryParse(s.Hotkey, out _hotkey))
            _hotkey = new HotkeyGesture(ModifierKeys.Control | ModifierKeys.Alt, Key.Space);

        HotkeyBox.Text = _hotkey.ToString();
        HideOnFocusLossBox.IsChecked = s.HideOnFocusLoss;
        StartWithWindowsBox.IsChecked = s.StartWithWindows;
        SplashBox.IsChecked = s.ShowSplash;
        FavoritesBox.IsChecked = s.FavoritesOnTop;
        SmoothCaretBox.IsChecked = s.SmoothCaret;
        StarfieldBox.IsChecked = s.ShowStarfield;
        AnimationsBox.IsChecked = s.ExtraAnimations;
        GpuBox.IsChecked = s.GpuRendering;
        ResultsSlider.Value = s.MaxVisibleResults;
        FontSizeSlider.Value = AppSettings.ClampFontSize(s.EditorFontSize);
        VersionText.Text = "v" + AppInfo.Version;

        ScreenFit.FitOnOpen(this, margin: 40);
        Appearance_Changed(this, new RoutedEventArgs());
        Gpu_Changed(this, new RoutedEventArgs());
    }

    private bool RestartNeeded => (GpuBox.IsChecked == true) != App.GpuActive;

    private void Gpu_Changed(object sender, RoutedEventArgs e)
    {
        if(GpuHint is null) return;

        GpuHint.Text = RestartNeeded
            ? "Takes effect after a restart."
            : "Uses ~100 MB more memory than software rendering.";

        GpuHint.Foreground = (Brush)FindResource(RestartNeeded ? "WarningBrush" : "TextFaintBrush");
    }

    private void Appearance_Changed(object sender, RoutedEventArgs e)
    {
        if(Stars is null || AnimationsBox is null) return;

        bool stars = StarfieldBox.IsChecked == true;
        Stars.Visibility = stars ? Visibility.Visible : Visibility.Collapsed;
        Stars.IsAnimated = stars && AnimationsBox.IsChecked == true;
    }

    private void HotkeyBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if(key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            HotkeyHint.Text = "Click the box, then press the new key combination.";
            HotkeyHint.Foreground = (Brush)FindResource("TextFaintBrush");
            Keyboard.ClearFocus();
            return;
        }

        if(key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin or Key.Tab)
            return;

        if(Keyboard.Modifiers == ModifierKeys.None)
        {
            HotkeyHint.Text = "Use at least one modifier (Ctrl, Alt, Shift or Win).";
            HotkeyHint.Foreground = (Brush)FindResource("WarningBrush");
            return;
        }

        _hotkey = new HotkeyGesture(Keyboard.Modifiers, key);
        HotkeyBox.Text = _hotkey.ToString();
        HotkeyHint.Text = "Got it. Save to apply.";
        HotkeyHint.Foreground = (Brush)FindResource("SuccessBrush");
    }

    private void HotkeyBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => App.Instance.SuspendHotkey(true);
    private void HotkeyBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => App.Instance.SuspendHotkey(false);

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var s = App.Settings.Clone();
        s.Hotkey = _hotkey.ToString();
        s.HideOnFocusLoss = HideOnFocusLossBox.IsChecked == true;
        s.StartWithWindows = StartWithWindowsBox.IsChecked == true;
        s.ShowSplash = SplashBox.IsChecked == true;
        s.FavoritesOnTop = FavoritesBox.IsChecked == true;
        s.SmoothCaret = SmoothCaretBox.IsChecked == true;
        s.ShowStarfield = StarfieldBox.IsChecked == true;
        s.ExtraAnimations = AnimationsBox.IsChecked == true;
        s.GpuRendering = GpuBox.IsChecked == true;
        s.MaxVisibleResults = (int)ResultsSlider.Value;
        s.EditorFontSize = FontSizeSlider.Value;

        var error = App.Instance.ApplySettings(s);

        if(error is null && RestartNeeded)
        {
            StatusText.Text = "Saved. Restart to switch the renderer.";
            StatusText.Foreground = (Brush)FindResource("WarningBrush");
            RestartButton.Visibility = Visibility.Visible;
            CancelButton.Content = "Later";
        }
        else if(error is null)
            Close();
        else
        {
            StatusText.Text = error;
            StatusText.Foreground = (Brush)FindResource("DangerBrush");
        }
    }

    private void OpenFeatures_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(AppPaths.Features) { UseShellExecute = true })?.Dispose();

    private void OpenSettingsJson_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("notepad.exe", $"\"{AppPaths.SettingsFile}\"") { UseShellExecute = true })?.Dispose();

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private void Restart_Click(object sender, RoutedEventArgs e) => App.Instance.Restart("--settings");

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if(e.Key == Key.Escape && !HotkeyBox.IsKeyboardFocused)
        {
            e.Handled = true;
            Close();
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if(e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    protected override void OnClosed(EventArgs e)
    {
        App.Instance.SuspendHotkey(false);
        base.OnClosed(e);
    }
}
