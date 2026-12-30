using System.Windows.Media;
using SqlWorkbench.DatabaseProviders.Contracts;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;

namespace SqlWorkbench.Editor;

internal sealed class AvalonCompletionItem(SqlCompletionItem item) : ICompletionData
{
    public ImageSource? Image => null;
    public string Text => item.Text;
    public double Priority => item.Priority;
    public object Content => item.Display ?? item.Text;
    public object Description => item.Detail;

    public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs)
    {
        int end = completionSegment.Offset + item.Insertion.Length;
        textArea.Document.Replace(completionSegment, item.Insertion);
        textArea.Caret.Offset = end - item.CaretFromEnd;
    }
}
