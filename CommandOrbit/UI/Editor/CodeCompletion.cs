using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CommandOrbit.Core;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;

namespace CommandOrbit.UI;

internal sealed class CodeCompletion
{
    private readonly TextArea _area;
    private readonly Func<ResolvedReferences> _references;
    private CompletionWindow? _window;
    private CancellationTokenSource? _cts;
    private int _request;

    public CodeCompletion(TextArea area, Func<ResolvedReferences> references)
    {
        _area = area;
        _references = references;
        area.TextEntering += OnTextEntering;
        area.TextEntered += OnTextEntered;
    }

    public bool IsOpen => _window is not null;

    internal int OpenCount { get; private set; }

    public void Close()
    {
        _cts?.Cancel();
        _window?.Close();
    }

    private void OnTextEntering(object sender, TextCompositionEventArgs e)
    {
        if(_window is null || e.Text.Length == 0 || IsIdentifierChar(e.Text[0])) return;

        if(e.Text[0] is '.' or '(' or '[' or ';' or ',' or ')' && _window.CompletionList.SelectedItem is { } item
            && TypedWord() is { Length: > 0 } typed && item.Text.StartsWith(typed, StringComparison.OrdinalIgnoreCase))
            _window.CompletionList.RequestInsertion(e);
        else
            _window.Close();
    }

    private void OnTextEntered(object sender, TextCompositionEventArgs e)
    {
        if(_window is not null || e.Text.Length != 1) return;

        char c = e.Text[0];
        int caret = _area.Caret.Offset;
        var doc = _area.Document;

        if(c == '.')
            Show(explicitRequest: false);
        else if(char.IsLetter(c) || c == '_')
        {
            if(caret < 2 || !IsIdentifierChar(doc.GetCharAt(caret - 2))) Show(explicitRequest: false);
        }
        else if(c == ' ')
        {
            var line = doc.GetLineByOffset(caret);
            string before = doc.GetText(line.Offset, caret - line.Offset).TrimStart();

            if(before is "using " or "using static ") Show(explicitRequest: false);
        }
    }

    public async void Show(bool explicitRequest)
    {
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        int request = ++_request;
        string code = _area.Document.Text;
        int caret = _area.Caret.Offset;
        var references = _references();

        CompletionSet set;

        try
        {
            set = await Task.Run(() => FeatureLoader.Complete(code, caret, references, explicitRequest, cts.Token), cts.Token);
        }
        catch(OperationCanceledException)
        {
            return;
        }
        catch(Exception ex)
        {
            AppPaths.Log(ex, "Completion");
            return;
        }

        if(request != _request || cts.IsCancellationRequested || set.Items.Count == 0 || !_area.IsKeyboardFocusWithin) return;

        int now = _area.Caret.Offset;

        if(now < set.Start || now - set.Start > 128 || set.Start > _area.Document.TextLength) return;

        string typed = _area.Document.GetText(set.Start, now - set.Start);

        if(!typed.All(IsIdentifierChar)) return;

        if(!explicitRequest && typed.Length > 0 && !set.Items.Any(i => i.Text.StartsWith(typed, StringComparison.OrdinalIgnoreCase)))
            return;

        Open(set, now, typed);
    }

    private void Open(CompletionSet set, int caret, string typed)
    {
        _window?.Close();

        var window = new CompletionWindow(_area)
        {
            StartOffset = set.Start,
            EndOffset = caret,
            CloseWhenCaretAtBeginning = typed.Length > 0,
            Width = 380,
            MaxHeight = 280,
            ResizeMode = ResizeMode.NoResize,
            Background = Theme.Popup,
            BorderBrush = Theme.Border,
            BorderThickness = new Thickness(1),
            Foreground = Theme.Text,
            FontFamily = (FontFamily)Application.Current.FindResource("MonoFont"),
            FontSize = 12.5,
            UseLayoutRounding = true,

            ShowActivated = false,   // otherwise the popup briefly takes focus and swallows keystrokes
        };

        RenderOptions.SetClearTypeHint(window, ClearTypeHint.Enabled);
        TextOptions.SetTextFormattingMode(window, TextFormattingMode.Display);
        TextOptions.SetTextHintingMode(window, TextHintingMode.Fixed);
        var list = window.CompletionList;
        list.IsFiltering = true;
        list.ListBox.Background = Brushes.Transparent;
        list.ListBox.Foreground = Theme.Text;
        list.ListBox.BorderThickness = new Thickness(0);
        list.ListBox.ItemContainerStyle = (Style)Application.Current.FindResource("CompletionItem");

        var data = list.CompletionData;

        foreach(var entry in set.Items) data.Add(new Item(entry));

        window.Closed += (_, _) =>
        {
            if(_window == window) _window = null;

            // Deferred because Tab/Enter close the window before the item is inserted; the items hold Roslyn symbols.
            _area.Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if(list.ListBox is { } box) box.ItemsSource = null;

                data.Clear();
            });
        };

        _window = window;
        OpenCount++;
        window.Show();

        if(typed.Length > 0) list.SelectItem(typed);
    }

    public bool CloseIfFullyTyped()
    {
        if(_window?.CompletionList.SelectedItem is not { } item || TypedWord() != item.Text) return false;

        _window.Close();
        return true;
    }

    private string TypedWord()
    {
        if(_window is null) return "";

        int caret = _area.Caret.Offset;
        return caret >= _window.StartOffset ? _area.Document.GetText(_window.StartOffset, caret - _window.StartOffset) : "";
    }

    private static bool IsIdentifierChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    private sealed class Item(CompletionEntry entry) : ICompletionData
    {
        public ImageSource Image => Theme.Marker(entry.Kind);
        public string Text => entry.Text;
        public object Content => entry.Text;

        public object Description => new TextBlock
        {
            Text = entry.Description,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 460,
            FontFamily = (FontFamily)Application.Current.FindResource("MonoFont"),
            FontSize = 12,
        };

        public double Priority => -entry.Text.Length;

        public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs) =>
            textArea.Document.Replace(completionSegment, entry.Text);
    }

    private static class Theme
    {
        public static readonly Brush Popup = Palette.Frozen(Color.FromRgb(0x14, 0x17, 0x1C));
        public static readonly Brush Border = Palette.Frozen(Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF));
        public static readonly Brush Text = Palette.Frozen(Color.FromRgb(0xD4, 0xD7, 0xDE));

        private static readonly Dictionary<CompletionKind, ImageSource> Markers = [];

        public static ImageSource Marker(CompletionKind kind)
        {
            if(Markers.TryGetValue(kind, out var image)) return image;

            var (color, square) = kind switch
            {
                CompletionKind.Method or CompletionKind.ExtensionMethod => (Color.FromRgb(0xD6, 0xD2, 0xB4), false),
                CompletionKind.Class or CompletionKind.Struct or CompletionKind.Interface or CompletionKind.Enum
                    or CompletionKind.Delegate or CompletionKind.TypeParameter => (Color.FromRgb(0x94, 0xBB, 0xAE), true),
                CompletionKind.Namespace => (Color.FromRgb(0x7A, 0x80, 0x8C), true),
                CompletionKind.Keyword => (Color.FromRgb(0xA9, 0x9B, 0xC4), true),
                CompletionKind.Local or CompletionKind.Parameter => (Color.FromRgb(0xD4, 0xD7, 0xDE), false),
                _ => (Color.FromRgb(0x8F, 0xA3, 0xC8), false),
            };

            var fill = Palette.Frozen(color);
            var group = new DrawingGroup();
            group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 12, 12))));

            group.Children.Add(new GeometryDrawing(fill, null, square
                ? new RectangleGeometry(new Rect(3, 3, 6, 6), 1.2, 1.2)
                : new EllipseGeometry(new Point(6, 6), 3, 3)));

            image = new DrawingImage(group);
            image.Freeze();
            Markers[kind] = image;
            return image;
        }
    }
}
