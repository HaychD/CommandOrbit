using System.Windows;
using System.Windows.Media;
using CommandOrbit.Core;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace CommandOrbit.UI;

internal sealed class DiagnosticMarkers : IBackgroundRenderer
{
    private static readonly Pen ErrorPen = MakePen(Color.FromRgb(0xE0, 0x8A, 0x8A));
    private static readonly Pen WarningPen = MakePen(Color.FromRgb(0xD6, 0xB4, 0x78));

    private readonly TextDocument _document;
    private readonly TextSegmentCollection<Marker> _markers;
    private readonly Dictionary<CompileDiagnostic, Marker> _byDiagnostic = new(ReferenceEqualityComparer.Instance);

    public DiagnosticMarkers(TextDocument document)
    {
        _document = document;
        _markers = new TextSegmentCollection<Marker>(document);
    }

    public KnownLayer Layer => KnownLayer.Selection;

    public void Set(IEnumerable<CompileDiagnostic> diagnostics)
    {
        _markers.Clear();
        _byDiagnostic.Clear();

        foreach(var d in diagnostics)
        {
            if(d.Line <= 0 || d.Line > _document.LineCount) continue;

            var line = _document.GetLineByNumber(d.Line);
            int offset = line.Offset + Math.Clamp(d.Column - 1, 0, line.Length);
            int end = WordEnd(offset, line.EndOffset);

            if(end == offset)
            {
                if(offset < line.EndOffset)
                {
                    int close = _document.GetCharAt(offset) == '"'
                        ? _document.IndexOf('"', offset + 1, line.EndOffset - offset - 1) : -1;

                    end = close > 0 ? close + 1 : offset + 1;
                }
                else if(offset > line.Offset)
                {
                    offset--;
                    end = offset + 1;
                }
            }

            var marker = new Marker(d.IsError) { StartOffset = offset, Length = end - offset };
            _markers.Add(marker);
            _byDiagnostic[d] = marker;
        }
    }

    public (int Offset, int Length)? Find(CompileDiagnostic d) =>
        _byDiagnostic.TryGetValue(d, out var m) && m.IsConnectedToCollection ? (m.StartOffset, m.Length) : null;

    private int WordEnd(int offset, int lineEnd)
    {
        int end = offset;

        while(end < lineEnd && (char.IsLetterOrDigit(_document.GetCharAt(end)) || _document.GetCharAt(end) == '_')) end++;

        return end;
    }

    public void Draw(TextView textView, DrawingContext dc)
    {
        if(_markers.Count == 0 || !textView.VisualLinesValid || textView.VisualLines.Count == 0) return;

        int start = textView.VisualLines[0].FirstDocumentLine.Offset;
        int end = textView.VisualLines[^1].LastDocumentLine.EndOffset;

        foreach(var marker in _markers.FindOverlappingSegments(start, end - start))
        {
            if(marker.Length == 0) continue;

            foreach(var r in BackgroundGeometryBuilder.GetRectsForSegment(textView, marker))
            {
                var geometry = new StreamGeometry();

                using(var ctx = geometry.Open())
                {
                    double y = r.Bottom - 1.5;
                    ctx.BeginFigure(new Point(r.Left, y), false, false);
                    bool up = true;

                    for(double x = r.Left + 2; x <= r.Right + 1; x += 2, up = !up)
                        ctx.LineTo(new Point(x, up ? y - 1.5 : y), true, false);
                }

                geometry.Freeze();
                dc.DrawGeometry(null, marker.IsError ? ErrorPen : WarningPen, geometry);
            }
        }
    }

    private static Pen MakePen(Color c)
    {
        var p = new Pen(Palette.Frozen(c), 1);
        p.Freeze();
        return p;
    }

    private sealed class Marker(bool isError) : TextSegment
    {
        public bool IsError { get; } = isError;
        public new bool IsConnectedToCollection => base.IsConnectedToCollection;
    }
}
