using System.Windows;
using System.Windows.Input;
using CommandOrbit.Core;
using ICSharpCode.AvalonEdit.Highlighting;

namespace CommandOrbit.UI;

public partial class EditorWindow
{
    internal string SelfTestZoom()
    {
        var fails = new List<string>();
        double before = App.Settings.EditorFontSize;
        SetFontSize(13, remember: false);
        SetFontSize(Code.FontSize + 1, remember: false);

        if(Code.FontSize != 14 || (string)ZoomBadge.Content != "108%" || ZoomBadge.Visibility != Visibility.Visible)
            fails.Add($"step gave {Code.FontSize} [{ZoomBadge.Content}]");

        SetFontSize(500, remember: false);

        if(Code.FontSize != AppSettings.MaxEditorFontSize) fails.Add($"max gave {Code.FontSize}");

        SetFontSize(1, remember: false);

        if(Code.FontSize != AppSettings.MinEditorFontSize) fails.Add($"min gave {Code.FontSize}");

        SetFontSize(AppSettings.DefaultEditorFontSize, remember: false);

        if(ZoomBadge.Visibility != Visibility.Collapsed) fails.Add("badge still shown at 100%");

        if(App.Settings.EditorFontSize != before || _fontSizeChanged) fails.Add("test touched settings");

        return fails.Count == 0 ? "PASS  Editor text size (steps, limits, reset)\n" : $"FAIL  Editor text size: {string.Join("; ", fails)}\n";
    }

    internal string SelfTestJump()
    {
        Code.Text = "public class Feature : IOrbitFeature\n{\n    public void Run(OrbitContext ctx)\n    {\n        int x = \"no\";\n    }\n}\n";
        string code = Code.Text;
        var result = FeatureLoader.Compile("JumpTest", code);
        ShowDiagnostics(result, anchored: true);
        var error = result.Diagnostics.First(d => d.IsError && d.Line > 0);
        Code.Document.Insert(0, "// a line added after checking\n");
        JumpTo(error);
        bool ok = Code.TextArea.Caret.Line == error.Line + 1 && Code.SelectedText == "\"no\"";
        _dirty = false;
        return $"{(ok ? "PASS" : "FAIL")}  Jump to error: {error.Id} reported Ln {error.Line}, caret Ln {Code.TextArea.Caret.Line}, selected [{Code.SelectedText}]\n";
    }

    internal string SelfTestTyping()
    {
        const string Before = "public class Feature : IOrbitFeature\n{\n    public void Run(OrbitContext ctx)\n    {\n        string? name = \"x\";\n        ";
        const string After = "\n    }\n}\n";
        string typed = "var msg = $\"Hello {name}, {{literal}} {DateTime.Now:HH:mm}\";\n        ctx.Show(msg);\n        Console.WriteLine(msg.Length);";
        Code.Text = Before + After;
        Code.TextArea.Caret.Offset = Before.Length;
        Keyboard.Focus(Code.TextArea);
        var log = new List<string>();

        foreach(char c in typed)
        {
            if(c == '\n') continue;

            Code.TextArea.PerformTextInput(c.ToString());
            Pump(c is '.' or ' ' ? 250 : 15);

            if(!Code.Text.StartsWith(Before, StringComparison.Ordinal)) { log.Add($"text before the caret changed at '{c}'"); break; }
        }

        _completion.Close();
        string got = Code.Text[Before.Length..^After.Length];
        string want = typed.Replace("\n", "");
        _dirty = false;

        return got == want && log.Count == 0
            ? $"PASS  Typing with completion (nothing eaten or replaced; list opened {_completion.OpenCount}x)\n"
            : $"FAIL  Typing with completion (list opened {_completion.OpenCount}x): got [{got}] {string.Join("; ", log)}\n";
    }

    internal string SelfTestCommit()
    {
        const string Before = "public class Feature : IOrbitFeature\n{\n    public void Run(OrbitContext ctx)\n    {\n        ";
        const string After = "\n    }\n}\n";
        var fails = new List<string>();

        foreach(var (key, typed, want) in new[] { (Key.Tab, "Console.WriteL", "Console.WriteLine"), (Key.Enter, "Environment.MachineN", "Environment.MachineName") })
        {
            Code.Text = Before + After;
            Code.TextArea.Caret.Offset = Before.Length;
            Keyboard.Focus(Code.TextArea);

            foreach(char c in typed)
            {
                Code.TextArea.PerformTextInput(c.ToString());
                Pump(c == '.' ? 400 : 15);
            }

            for(int i = 0; i < 100 && !_completion.IsOpen; i++) Pump(20);

            var source = PresentationSource.FromVisual(Code.TextArea);

            foreach(var routed in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent })
            {
                var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = routed };
                Code.TextArea.RaiseEvent(args);

                if(args.Handled) break;
            }

            Pump(50);
            string got = Code.Text[Before.Length..^After.Length];

            if(got != want) fails.Add($"{key} gave [{got}]{(_completion.IsOpen ? " (list still open)" : "")}");

            _completion.Close();
        }

        _dirty = false;
        return fails.Count == 0 ? "PASS  Completion commits with Tab and Enter\n" : $"FAIL  Completion commit: {string.Join("; ", fails)}\n";
    }

    private static void Pump(int ms)
    {
        var until = DateTime.UtcNow.AddMilliseconds(ms);

        while(DateTime.UtcNow < until)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();

            System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                () => frame.Continue = false);

            System.Windows.Threading.Dispatcher.PushFrame(frame);
            Thread.Sleep(5);
        }
    }

    internal string SelfTestHighlight()
    {
        Code.Text = "var s = $\"Hi {name.Length}, {{x}} {n:N2} {(a ? 1 : 2)}\" + \"{plain}\" + $@\"{v}\" + $$\"\"\"{x}{{y}}\"\"\";";
        var highlighter = new DocumentHighlighter(Code.Document, _highlighting!);
        var line = highlighter.HighlightLine(1);
        string text = Code.Text;

        string? ColorAt(string find, int skip = 0)
        {
            int at = text.IndexOf(find, StringComparison.Ordinal) + skip;

            return line.Sections.Where(s => s.Offset <= at && at < s.Offset + s.Length)
                .OrderBy(s => s.Length).FirstOrDefault()?.Color?.Name;
        }

        var expect = new (string Find, int Skip, string Color)[]
        {
            ("{name", 0, "Interpolation"), ("{name", 1, "InterpolationCode"), ("Length}", 0, "Type"), ("Length}", 6, "Interpolation"),
            ("{{x}}", 0, "String"), ("Hi ", 0, "String"), (":N2", 0, "FormatSpecifier"), ("? 1 :", 4, "Punctuation"),
            ("\"{plain}\"", 1, "String"), ("{v}", 1, "InterpolationCode"), ("{x}{{y}}", 0, "String"), ("{{y}}", 0, "Interpolation"),
        };

        var fails = expect.Where(e => ColorAt(e.Find, e.Skip) != e.Color)
            .Select(e => $"{e.Find}+{e.Skip}={ColorAt(e.Find, e.Skip) ?? "none"} (want {e.Color})").ToList();

        highlighter.Dispose();
        _dirty = false;
        return fails.Count == 0 ? "PASS  Interpolated string colours\n" : $"FAIL  Interpolated string colours: {string.Join("; ", fails)}\n";
    }

    internal string SelfTestIndent()
    {
        var doc = Code.Document;

        string Line(int n) => doc.GetText(doc.GetLineByNumber(n));

        var area = Code.TextArea;
        var fails = new List<string>();

        Code.Text = "class A\n{\n    void M()\n    {";
        area.Caret.Offset = doc.TextLength;
        area.PerformTextInput("\n");

        if(Line(5) != "        ") fails.Add($"enter after {{ gave [{Line(5)}]");

        area.PerformTextInput("}");

        if(Line(5) != "    }") fails.Add($"typed }} gave [{Line(5)}]");

        Code.Text = "class A\n{\n    void M()\n    {\n        if (x)";
        area.Caret.Offset = doc.TextLength;
        area.PerformTextInput("\n");
        area.PerformTextInput("{");
        area.PerformTextInput("\n");

        if(Line(6) != "        {" || Line(7) != "            ") fails.Add($"{{ under if gave [{Line(6)}|{Line(7)}]");

        Code.Text = "class A\n{\n    void M()\n    {}\n}";
        area.Caret.Offset = doc.GetLineByNumber(4).Offset + 5;
        _indent.SplitBraces();

        if(Line(4) != "    {" || Line(5) != "        " || Line(6) != "    }" || area.Caret.Line != 5 || area.Caret.Column != 9)
            fails.Add($"enter in {{}} gave [{Line(4)}|{Line(5)}|{Line(6)}] caret {area.Caret.Line}:{area.Caret.Column}");

        _indent.OutdentBackspace();

        if(Line(5) != "    ") fails.Add($"backspace gave [{Line(5)}]");

        _dirty = false;

        return fails.Count == 0
            ? "PASS  Editor indentation (enter, {}, }, backspace)\n"
            : $"FAIL  Editor indentation: {string.Join("; ", fails)}\n";
    }
}
