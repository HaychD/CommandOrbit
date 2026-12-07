using System.Windows.Input;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Indentation.CSharp;

namespace CommandOrbit.UI;

internal sealed class SmartIndent
{
    private readonly TextArea _area;
    private readonly CSharpIndentationStrategy _strategy;

    public SmartIndent(TextArea area)
    {
        _area = area;
        _strategy = new CSharpIndentationStrategy(area.Options);
        area.IndentationStrategy = _strategy;
        area.PreviewKeyDown += OnPreviewKeyDown;
        area.TextEntered += OnTextEntered;
    }

    private TextDocument Doc => _area.Document;
    private int IndentSize => Math.Max(1, _area.Options.IndentationSize);

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if(Keyboard.Modifiers != ModifierKeys.None || !_area.Selection.IsEmpty) return;

        if(e.Key == Key.Enter) e.Handled = SplitBraces();
        else if(e.Key == Key.Back) e.Handled = OutdentBackspace();
    }

    private void OnTextEntered(object sender, TextCompositionEventArgs e)
    {
        if(e.Text is "}" or "{") AlignBrace();
    }

    internal bool SplitBraces()
    {
        int caret = _area.Caret.Offset;
        var line = Doc.GetLineByOffset(caret);
        string before = Doc.GetText(line.Offset, caret - line.Offset);
        string after = Doc.GetText(caret, line.EndOffset - caret);
        string beforeTrim = before.TrimEnd(), afterTrim = after.TrimStart();

        if(!beforeTrim.EndsWith('{') || !afterTrim.StartsWith('}')) return false;

        string newLine = TextUtilities.GetNewLineFromDocument(Doc, line.LineNumber);

        using(Doc.RunUpdate())
        {
            int start = line.Offset + beforeTrim.Length;
            int end = caret + (after.Length - afterTrim.Length);
            Doc.Replace(start, end - start, newLine + newLine);
            var middle = Doc.GetLineByNumber(line.LineNumber + 1);
            _strategy.IndentLine(Doc, middle.NextLine!);
            _strategy.IndentLine(Doc, middle);
            _area.Caret.Offset = middle.EndOffset;
        }

        _area.Caret.BringCaretToView();
        return true;
    }

    internal bool OutdentBackspace()
    {
        int caret = _area.Caret.Offset;
        var line = Doc.GetLineByOffset(caret);
        int column = caret - line.Offset;

        if(column == 0) return false;

        for(int i = line.Offset; i < caret; i++)
            if(Doc.GetCharAt(i) != ' ') return false;

        int remove = (column - 1) % IndentSize + 1;
        Doc.Remove(caret - remove, remove);
        return true;
    }

    internal void AlignBrace()
    {
        var line = Doc.GetLineByOffset(_area.Caret.Offset);
        string text = Doc.GetText(line).Trim();

        if(text is not ("}" or "{")) return;

        using(Doc.RunUpdate()) _strategy.IndentLine(Doc, line);

        _area.Caret.Offset = line.EndOffset;
    }
}
