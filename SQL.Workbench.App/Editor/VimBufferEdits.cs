using System.Windows.Documents;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Document;

namespace SqlWorkbench.Editor;

internal readonly record struct VimRegister(string Text, bool Linewise, bool Blockwise = false)
{
    public static VimRegister FromClipboard(string text)
    {
        int delimiterLength = text.EndsWith("\r\n", StringComparison.Ordinal) ? 2
            : text.EndsWith('\n') || text.EndsWith('\r') ? 1 : 0;
        return new VimRegister(text[..(text.Length - delimiterLength)], delimiterLength > 0);
    }
}

internal sealed class VimRegisterStore
{
    public VimRegister? Register { get; set; }
}

internal sealed class VimBufferEdits(VimRegisterStore? sharedRegister = null)
{
    private readonly VimRegisterStore registerStore = sharedRegister ?? new VimRegisterStore();

    public VimRegister? Register
    {
        get => registerStore.Register;
        private set => registerStore.Register = value;
    }

    public void EditCharacters(TextDocument document, int start, int end, char operation)
    {
        if (start == end)
        {
            return;
        }
        Register = new VimRegister(document.GetText(start, end - start), false);
        if (operation != 'y')
        {
            document.Remove(start, end - start);
        }
    }

    public int EditLines(TextDocument document, DocumentLine first, DocumentLine last, char operation)
    {
        int start = first.Offset;
        Register = new VimRegister(document.GetText(start, last.EndOffset - start), true);
        if (operation == 'c')
        {
            document.Remove(start, last.EndOffset - start);
        }
        else if (operation == 'd')
        {
            if (last.DelimiterLength == 0 && first.PreviousLine is { } previous)
            {
                start = previous.EndOffset;
            }
            document.Remove(start, last.Offset + last.TotalLength - start);
            start = document.GetLineByOffset(start).Offset;
        }
        return start;
    }

    public void EditBlock(RectangleSelection selection, char operation)
    {
        Register = new VimRegister(selection.GetText(), Linewise: false, Blockwise: true);
        if (operation != 'y')
        {
            selection.ReplaceSelectionWithText(string.Empty);
        }
    }

    public static int Paste(TextDocument document, int caret, VimRegister content, bool before, int repeat)
    {
        var line = document.GetLineByOffset(caret);
        if (!content.Linewise)
        {
            int offset = before ? caret : Math.Min(VimTextObjects.Step(document, caret, LogicalDirection.Forward), line.EndOffset);
            string text = string.Concat(Enumerable.Repeat(content.Text, repeat));
            document.Insert(offset, text);
            return VimTextObjects.Step(document, offset + text.Length, LogicalDirection.Backward);
        }

        string newline = TextUtilities.GetNewLineFromDocument(document, line.LineNumber);
        string lines = string.Join(newline, Enumerable.Repeat(content.Text, repeat));
        if (!before && line.DelimiterLength == 0)
        {
            int end = line.EndOffset;
            document.Insert(end, newline + lines);
            return end + newline.Length;
        }

        int insertion = before ? line.Offset : line.Offset + line.TotalLength;
        document.Insert(insertion, lines + newline);
        return insertion;
    }

    public void PasteOver(TextDocument document, int start, int end, VimRegister content, bool linewise, bool preserveRegister, int repeat)
    {
        string newline = TextUtilities.GetNewLineFromDocument(document, document.GetLineByOffset(start).LineNumber);
        string replacement = content.Linewise
            ? string.Join(newline, Enumerable.Repeat(content.Text, repeat))
            : string.Concat(Enumerable.Repeat(content.Text, repeat));
        if (content.Linewise && !linewise)
        {
            replacement = newline + replacement + newline;
        }
        if (!preserveRegister)
        {
            Register = new VimRegister(document.GetText(start, end - start), linewise);
        }
        document.Replace(start, end - start, replacement);
    }

    public void PasteOverBlock(RectangleSelection selection, VimRegister content, bool preserveRegister)
    {
        if (!preserveRegister)
        {
            Register = new VimRegister(selection.GetText(), Linewise: false, Blockwise: true);
        }
        selection.ReplaceSelectionWithText(content.Text);
    }

    public static int JoinLines(TextDocument document, int caret, int lines)
    {
        var line = document.GetLineByOffset(caret);
        int joinOffset = line.EndOffset;
        using (document.RunUpdate())
        {
            for (int i = 1; i < lines && line.NextLine is { } next; i++)
            {
                int end = next.Offset;
                while (end < next.EndOffset && document.GetCharAt(end) is ' ' or '\t')
                {
                    end++;
                }
                string separator = line.Length > 0 && end < next.EndOffset &&
                    !char.IsWhiteSpace(document.GetCharAt(line.EndOffset - 1)) ? " " : "";
                document.Replace(line.EndOffset, end - line.EndOffset, separator);
            }
        }
        return joinOffset;
    }
}
