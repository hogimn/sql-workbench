namespace SqlWorkbench.QueryEditing;

internal readonly record struct SqlToken(
    string Text, int Index, bool IsComment, bool IsIncomplete, bool IsBind,
    bool IsQuoted = false, bool IsStatementSeparator = false, bool SuppressAtEnd = false)
{
    public int Length => Text.Length;
    public int End => Index + Length;

    public bool ContainsCaret(int caret) => Index < caret && caret <= End;
}
