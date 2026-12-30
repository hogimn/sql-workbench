using System.Windows.Documents;
using ICSharpCode.AvalonEdit.Document;

namespace SqlWorkbench.Editor;

internal static class VimTextObjects
{
    public static (int Start, int End)? Find(TextDocument document, int caret, char target, bool around, int count) =>
        target switch
        {
            'w' or 'W' => FindWord(document, caret, around, count),
            '\'' or '"' => FindQuote(document, caret, target, around),
            '(' or ')' or 'b' => FindEnclosingPair(document, caret, '(', ')', around, count),
            '[' or ']' => FindEnclosingPair(document, caret, '[', ']', around, count),
            '{' or '}' or 'B' => FindEnclosingPair(document, caret, '{', '}', around, count),
            _ => null
        };

    public static int Step(TextDocument document, int offset, LogicalDirection direction)
    {
        int next = TextUtilities.GetNextCaretPosition(document, offset, direction, CaretPositioningMode.Normal);
        return next < 0 ? offset : next;
    }

    public static int WordEnd(TextDocument document, int start)
    {
        int offset = Step(document, start, LogicalDirection.Forward);
        while (offset < document.TextLength && char.IsWhiteSpace(document.GetCharAt(offset)))
        {
            offset = Step(document, offset, LogicalDirection.Forward);
        }
        int end = TextUtilities.GetNextCaretPosition(document, offset, LogicalDirection.Forward, CaretPositioningMode.WordBorderOrSymbol);
        return Step(document, end < 0 ? document.TextLength : end, LogicalDirection.Backward);
    }

    public static int? FindMatchingBracket(TextDocument document, int caret)
    {
        int lineEnd = document.GetLineByOffset(caret).EndOffset;
        for (int offset = caret; offset < lineEnd; offset++)
        {
            char current = document.GetCharAt(offset);
            switch (current)
            {
                case '(':
                case '[':
                case '{':
                    return FindPartner(document, offset, current, current == '(' ? ')' : current == '[' ? ']' : '}', 1);
                case ')':
                case ']':
                case '}':
                    return FindPartner(document, offset, current, current == ')' ? '(' : current == ']' ? '[' : '{', -1);
            }
        }
        return null;
    }

    private static (int, int)? FindWord(TextDocument document, int caret, bool around, int count)
    {
        if (caret == document.TextLength)
        {
            return null;
        }

        int start = caret;
        int end = caret;
        if (char.IsWhiteSpace(document.GetCharAt(caret)))
        {
            while (start > 0 && char.IsWhiteSpace(document.GetCharAt(start - 1)))
            {
                start--;
            }
            while (end < document.TextLength && char.IsWhiteSpace(document.GetCharAt(end)))
            {
                end++;
            }
        }
        else
        {
            start = Math.Max(0, TextUtilities.GetNextCaretPosition(document, Step(document, caret, LogicalDirection.Forward),
                LogicalDirection.Backward, CaretPositioningMode.WordStartOrSymbol));
            int boundary = TextUtilities.GetNextCaretPosition(document, caret, LogicalDirection.Forward,
                CaretPositioningMode.WordBorderOrSymbol);
            end = boundary < 0 ? document.TextLength : boundary;
        }

        for (int i = 1; i < count && end < document.TextLength; i++)
        {
            end = Step(document, WordEnd(document, Step(document, end, LogicalDirection.Backward)), LogicalDirection.Forward);
        }
        if (around)
        {
            int wordEnd = end;
            while (end < document.TextLength && document.GetCharAt(end) is ' ' or '\t')
            {
                end++;
            }
            if (end == wordEnd)
            {
                while (start > 0 && document.GetCharAt(start - 1) is ' ' or '\t')
                {
                    start--;
                }
            }
        }
        return (start, end);
    }

    private static (int, int)? FindEnclosingPair(TextDocument document, int caret, char open, char close, bool around, int count)
    {
        int depth = 0;
        for (int start = Math.Min(caret, document.TextLength - 1); start >= 0; start--)
        {
            char current = document.GetCharAt(start);
            if (current == open)
            {
                if (depth > 0)
                {
                    depth--;
                }
                else if (--count == 0)
                {
                    int? end = FindPartner(document, start, open, close, 1);
                    return end is { } boundary && boundary >= caret
                        ? (around ? start : start + 1, around ? boundary + 1 : boundary)
                        : null;
                }
            }
            else if (current == close && start != caret)
            {
                depth++;
            }
        }
        return null;
    }

    private static (int, int)? FindQuote(TextDocument document, int caret, char quote, bool around)
    {
        var line = document.GetLineByOffset(caret);
        int start = -1;
        for (int offset = line.Offset; offset < line.EndOffset; offset++)
        {
            if (document.GetCharAt(offset) != quote)
            {
                continue;
            }
            if (start < 0)
            {
                start = offset;
            }
            else if (offset + 1 < line.EndOffset && document.GetCharAt(offset + 1) == quote)
            {
                offset++;
            }
            else if (offset >= caret)
            {
                return (around ? start : start + 1, around ? offset + 1 : offset);
            }
            else
            {
                start = -1;
            }
        }
        return null;
    }

    private static int? FindPartner(TextDocument document, int start, char opening, char closing, int direction)
    {
        int depth = 1;
        for (int i = start + direction; i >= 0 && i < document.TextLength; i += direction)
        {
            char current = document.GetCharAt(i);
            if (current == opening)
            {
                depth++;
            }
            else if (current == closing && --depth == 0)
            {
                return i;
            }
        }
        return null;
    }
}