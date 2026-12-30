using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace SqlWorkbench.Editor;

internal readonly record struct VimSearchMatch(int Offset, int Length) : ISegment
{
    public int EndOffset => Offset + Length;
}

internal sealed class VimSearchHighlight : IBackgroundRenderer
{
    private readonly TextView view;
    private IReadOnlyList<VimSearchMatch> matches = [];

    public VimSearchHighlight(TextView view)
    {
        this.view = view;
        view.BackgroundRenderers.Add(this);
    }

    public KnownLayer Layer => KnownLayer.Selection;

    public void SetMatches(IReadOnlyList<VimSearchMatch> value)
    {
        if (matches.Count == 0 && value.Count == 0)
        {
            return;
        }
        matches = value;
        view.InvalidateLayer(Layer);
    }

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        if (matches.Count == 0 || !textView.VisualLinesValid || textView.VisualLines.Count == 0 ||
            textView.TryFindResource("WorkbenchSearchMatch") is not Brush brush)
        {
            return;
        }

        int start = textView.VisualLines[0].FirstDocumentLine.Offset;
        int end = textView.VisualLines[^1].LastDocumentLine.EndOffset;
        int first = 0;
        int last = matches.Count;
        while (first < last)
        {
            int middle = first + (last - first) / 2;
            if (matches[middle].EndOffset <= start)
            {
                first = middle + 1;
            }
            else
            {
                last = middle;
            }
        }

        var geometry = new BackgroundGeometryBuilder();
        for (int index = first; index < matches.Count && matches[index].Offset < end; index++)
        {
            var match = matches[index];
            if (match.Length > 0 && match.EndOffset <= textView.Document.TextLength)
            {
                geometry.AddSegment(textView, match);
            }
        }
        if (geometry.CreateGeometry() is { } highlight)
        {
            drawingContext.DrawGeometry(brush, null, highlight);
        }
    }
}
