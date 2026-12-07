using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml;
using CommandOrbit.Core;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;
using Microsoft.Win32;

namespace CommandOrbit.UI;

public partial class EditorWindow : Window
{
    private static IHighlightingDefinition? _highlighting;

    private readonly FeatureStore _store;
    private Feature? _feature;
    private string? _newIconSource;
    private bool _clearIcon;
    private bool _busy;
    private bool _dirty;
    private bool _closed;
    private bool _discardArmed;
    private DiagnosticMarkers _markers = null!;
    private SmartIndent _indent = null!;
    private SmoothCaret? _caret;
    private bool _fontSizeChanged;
    private CodeCompletion _completion = null!;
    private List<string> _references = [];
    private ResolvedReferences? _resolved;

    public event Action<Feature>? RunRequested;

    public EditorWindow(FeatureStore store, Feature? feature, string? suggestedName)
    {
        _store = store;
        _feature = feature;
        InitializeComponent();

        NativeChrome.Apply(this, resizable: true);
        ApplyStars();
        ScreenFit.FitOnOpen(this);
        FeatureLoader.WarmupCompiler();
        SetupEditor();

        if(feature is not null)
        {
            TitleText.Text = $"Edit · {feature.Name}";
            NameBox.Text = feature.Name;
            DescriptionBox.Text = feature.Manifest.Description;
            KeywordsBox.Text = string.Join(", ", feature.Manifest.Keywords);
            Code.Text = File.Exists(feature.CodePath) ? File.ReadAllText(feature.CodePath) : SampleFeatures.NewFeatureTemplate;
            IconPreview.Image = IconCache.Load(feature.IconPath);
            _references = [.. feature.Manifest.References];
        }
        else
        {
            TitleText.Text = "New feature";
            NameBox.Text = suggestedName ?? "";
            Code.Text = SampleFeatures.NewFeatureTemplate;
        }

        UpdateIconPreview();
        UpdateReferencesButton();
        SetStatus("Ctrl+Space suggest    Ctrl+B check    Ctrl+S save", "TextFaintBrush");
        _dirty = false;

        Loaded += (_, _) =>
        {
            if(string.IsNullOrWhiteSpace(NameBox.Text)) NameBox.Focus();
            else Code.Focus();
        };
    }

    private void SetupEditor()
    {
        if(_highlighting is null)
        {
            var info = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/CSharp-Dark.xshd"));
            using var reader = XmlReader.Create(info!.Stream);
            _highlighting = HighlightingLoader.Load(reader, HighlightingManager.Instance);
        }

        Code.SyntaxHighlighting = _highlighting;
        Code.Options.ConvertTabsToSpaces = true;
        Code.Options.IndentationSize = 4;
        Code.Options.HighlightCurrentLine = true;
        Code.Options.EnableHyperlinks = false;
        Code.TextArea.Caret.CaretBrush = (Brush)FindResource("TextBrush");
        Code.TextArea.SelectionBrush = Palette.Frozen(Color.FromArgb(0x48, 0x8F, 0xA3, 0xC8));
        Code.TextArea.SelectionBorder = null;
        Code.TextArea.SelectionForeground = null;
        Code.TextArea.TextView.CurrentLineBackground = Palette.Frozen(Color.FromArgb(8, 255, 255, 255));
        var noBorder = new Pen(Brushes.Transparent, 0);
        noBorder.Freeze();
        Code.TextArea.TextView.CurrentLineBorder = noBorder;
        Code.TextArea.Margin = new Thickness(4, 0, 0, 0);
        Code.TextChanged += (_, _) => MarkDirty();

        _indent = new SmartIndent(Code.TextArea);

        if(App.Settings.SmoothCaret) _caret = new SmoothCaret(Code.TextArea, (Brush)FindResource("TextBrush"));

        SetFontSize(App.Settings.EditorFontSize, remember: false);

        _completion = new CodeCompletion(Code.TextArea, CurrentReferences);

        _markers = new DiagnosticMarkers(Code.Document);
        Code.TextArea.TextView.BackgroundRenderers.Add(_markers);
    }

    private void MarkDirty()
    {
        _discardArmed = false;

        if(_dirty) return;

        _dirty = true;
        SetStatus("Unsaved changes", "TextFaintBrush");
    }

    private ResolvedReferences CurrentReferences() =>
        _resolved ??= _references.Count == 0 ? Core.ResolvedReferences.None : FeatureReferences.Resolve(_references, _feature?.Folder);

    private void UpdateReferencesButton() =>
        ReferencesButton.Content = _references.Count == 0 ? "References" : $"References ({_references.Count})";

    private void References_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ReferencesWindow(_references, _feature?.Folder) { Owner = this };

        if(dialog.ShowDialog() != true) return;

        _resolved = null;

        if(dialog.References.SequenceEqual(_references)) return;

        _references = [.. dialog.References];
        UpdateReferencesButton();
        MarkDirty();
        SetStatus("References changed. Save to keep them (Ctrl+B checks the code against them).", "TextFaintBrush");
    }

    private void Field_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => MarkDirty();

    private void NameBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        UpdateIconPreview();
        MarkDirty();
    }

    private void UpdateIconPreview()
    {
        IconPreview.Seed = NameBox.Text;
        IconPreview.Label = NameBox.Text.Trim();
        ResetIconButton.Visibility = IconPreview.Image is null ? Visibility.Hidden : Visibility.Visible;
    }

    private void PickIcon_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose an icon",
            Filter = "Images|*.png;*.jpg;*.jpeg;*.ico;*.bmp;*.gif|All files|*.*",
        };

        if(dialog.ShowDialog(this) != true) return;

        var image = IconCache.Load(dialog.FileName);

        if(image is null)
        {
            SetStatus("That file couldn't be loaded as an image.", "DangerBrush");
            return;
        }

        _newIconSource = dialog.FileName;
        _clearIcon = false;
        IconPreview.Image = image;
        UpdateIconPreview();
        MarkDirty();
    }

    private void ResetIcon_Click(object sender, RoutedEventArgs e)
    {
        _newIconSource = null;
        _clearIcon = true;
        IconPreview.Image = null;
        UpdateIconPreview();
        MarkDirty();
    }

    private Task<CompileResult?> ValidateAsync() => ValidateAsync(Code.Text);

    private async Task<CompileResult?> ValidateAsync(string code)
    {
        SetStatus("Compiling…", "TextDimBrush");
        string name = NameBox.Text.Trim();

        try
        {
            var references = CurrentReferences();
            var result = await Task.Run(() => FeatureLoader.Compile(name.Length == 0 ? "Feature" : name, code, references));

            if(_closed) return result;

            ShowDiagnostics(result, anchored: Code.Text == code);
            return result;
        }
        catch(Exception ex)
        {
            AppPaths.Log(ex, "Validate");
            SetStatus($"Compiler failure: {ex.Message}", "DangerBrush");
            return null;
        }
    }

    private void ShowDiagnostics(CompileResult result, bool anchored)
    {
        DiagnosticsList.ItemsSource = result.Diagnostics;
        DiagnosticsPanel.Visibility = result.Diagnostics.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _markers.Set(anchored ? result.Diagnostics : []);
        Code.TextArea.TextView.InvalidateLayer(_markers.Layer);

        if(result.Success)
            SetStatus(result.WarningCount == 0 ? "No errors" : $"No errors, {result.WarningCount} warning(s)", "SuccessBrush");
        else
            SetStatus($"{result.ErrorCount} error(s). Click one (or press F8) to jump to it.", "DangerBrush");
    }

    private async Task<Feature?> SaveAsync(bool requireValid)
    {
        string name = NameBox.Text.Trim();

        if(name.Length == 0)
        {
            SetStatus("Give the feature a name first.", "DangerBrush");
            NameBox.Focus();
            return null;
        }

        string code = Code.Text;
        var result = await ValidateAsync(code);

        if(result is null || _closed) return null;

        if(!result.Success && requireValid) return null;

        try
        {
            var keywords = KeywordsBox.Text
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            _feature = _store.Save(_feature, name, DescriptionBox.Text, keywords, code, _newIconSource, _clearIcon, _references);
            _references = [.. _feature.Manifest.References];
            _resolved = null;
            UpdateReferencesButton();

            if(result.Success)
            {
                result.References = FeatureLoader.ReferencesOf(_feature);
                FeatureLoader.CacheBuild(code, result);
            }

            _dirty = Code.Text != code;
            _newIconSource = null;
            _clearIcon = false;
            TitleText.Text = $"Edit · {_feature.Name}";

            if(result.Success) SetStatus($"Saved to {_feature.Folder}", "SuccessBrush");
            else SetStatus($"Saved, but it has {result.ErrorCount} error(s) and won't run until they're fixed.", "WarningBrush");

            return _feature;
        }
        catch(Exception ex)
        {
            AppPaths.Log(ex, "Save feature");
            SetStatus(ex.Message, "DangerBrush");
            return null;
        }
    }

    private async Task Guard(Func<Task> action)
    {
        if(_busy) return;

        _busy = true;

        try { await action(); }
        finally { _busy = false; }
    }

    private async void Validate_Click(object sender, RoutedEventArgs e) => await Guard(ValidateAsync);

    private async void Save_Click(object sender, RoutedEventArgs e) => await Guard(() => SaveAsync(requireValid: false));

    private async void SaveRun_Click(object sender, RoutedEventArgs e) => await Guard(SaveAndRunAsync);

    private async Task SaveAndRunAsync()
    {
        var saved = await SaveAsync(requireValid: true);

        if(saved is null || _closed) return;

        _dirty = false;
        Close();
        RunRequested?.Invoke(saved);
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if(_dirty && !_discardArmed)
        {
            e.Cancel = true;
            _discardArmed = true;
            SetStatus("Unsaved changes. Close again to discard them, or press Ctrl+S to save.", "WarningBrush");
            return;
        }

        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        _completion.Close();
        FeatureLoader.EndCompletion();

        if(_fontSizeChanged)
        {
            try { SettingsStore.Save(App.Settings); }
            catch(Exception ex) { AppPaths.Log(ex, "Save editor text size"); }
        }

        base.OnClosed(e);
    }

    private void SetFontSize(double size, bool remember = true)
    {
        size = AppSettings.ClampFontSize(size);
        bool changed = size != Code.FontSize;
        _caret?.Jump();
        Code.FontSize = size;
        int percent = (int)Math.Round(size / AppSettings.DefaultEditorFontSize * 100);
        ZoomBadge.Content = $"{percent}%";
        ZoomBadge.Visibility = percent == 100 ? Visibility.Collapsed : Visibility.Visible;

        if(!remember || !changed) return;

        App.Settings.EditorFontSize = size;
        _fontSizeChanged = true;
    }

    internal void ApplySettings()
    {
        SetFontSize(App.Settings.EditorFontSize, remember: false);
        ApplyStars();
    }

    private void ApplyStars()
    {
        var s = App.Settings;
        Stars.Visibility = s.ShowStarfield ? Visibility.Visible : Visibility.Collapsed;
        Stars.IsAnimated = s.ShowStarfield && s.ExtraAnimations;
    }

    private void Code_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if(!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;

        e.Handled = true;
        SetFontSize(Code.FontSize + Math.Sign(e.Delta));
    }

    private void ZoomReset_Click(object sender, RoutedEventArgs e)
    {
        SetFontSize(AppSettings.DefaultEditorFontSize);
        Code.TextArea.Focus();
    }

    private void DiagnosticsList_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if(ItemsControl.ContainerFromElement(DiagnosticsList, (DependencyObject)e.OriginalSource)
            is ListBoxItem { DataContext: CompileDiagnostic d })
        {
            DiagnosticsList.SelectedItem = d;
            JumpTo(d);
        }
    }

    private void CycleDiagnostics(int step)
    {
        if(DiagnosticsList.ItemsSource is not IReadOnlyList<CompileDiagnostic> list || list.Count == 0) return;

        int i = DiagnosticsList.SelectedIndex;

        for(int n = 0; n < list.Count; n++)
        {
            i = i < 0 ? (step > 0 ? 0 : list.Count - 1) : (i + step + list.Count) % list.Count;

            if(list[i].Line <= 0) continue;

            DiagnosticsList.SelectedIndex = i;
            DiagnosticsList.ScrollIntoView(list[i]);
            JumpTo(list[i]);
            return;
        }
    }

    private void JumpTo(CompileDiagnostic d)
    {
        var doc = Code.Document;
        int offset, length;

        if(_markers.Find(d) is { } at)
            (offset, length) = at;
        else
        {
            if(d.Line <= 0) return;

            var line = doc.GetLineByNumber(Math.Min(d.Line, doc.LineCount));
            offset = line.Offset + Math.Clamp(d.Column - 1, 0, line.Length);
            length = 0;
        }

        offset = Math.Min(offset, doc.TextLength);
        length = Math.Min(length, doc.TextLength - offset);
        Code.Select(offset, length);
        var loc = doc.GetLocation(offset);
        Code.ScrollTo(loc.Line, loc.Column);
        Code.TextArea.Focus();
        Keyboard.Focus(Code.TextArea);
    }

    private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);

        switch(e.Key)
        {
            case Key.S when ctrl:
                e.Handled = true;
                await Guard(() => SaveAsync(requireValid: false));
                break;
            case Key.B when ctrl:
                e.Handled = true;
                await Guard(ValidateAsync);
                break;
            case Key.Enter when ctrl:
                e.Handled = true;
                await Guard(SaveAndRunAsync);
                break;
            case Key.Enter when _completion.IsOpen && Keyboard.Modifiers == ModifierKeys.None:
                _completion.CloseIfFullyTyped();
                break;
            case Key.OemPlus or Key.Add when ctrl:
                e.Handled = true;
                SetFontSize(Code.FontSize + 1);
                break;
            case Key.OemMinus or Key.Subtract when ctrl:
                e.Handled = true;
                SetFontSize(Code.FontSize - 1);
                break;
            case Key.D0 or Key.NumPad0 when ctrl:
                e.Handled = true;
                SetFontSize(AppSettings.DefaultEditorFontSize);
                break;
            case Key.F8:
                e.Handled = true;
                CycleDiagnostics(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : +1);
                break;
            case Key.Space when ctrl:
                e.Handled = true;

                if(Code.TextArea.IsKeyboardFocusWithin) _completion.Show(explicitRequest: true);

                break;
            case Key.Escape:
                e.Handled = true;

                if(_completion.IsOpen) _completion.Close();
                else Close();

                break;
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if(e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void SetStatus(string text, string brushKey)
    {
        StatusText.Text = text;
        StatusText.ToolTip = text.Length > 60 ? text : null;
        var brush = (Brush)FindResource(brushKey);
        StatusDot.Fill = brush;
        StatusText.Foreground = brushKey == "TextFaintBrush" ? (Brush)FindResource("TextDimBrush") : brush;
    }
}
