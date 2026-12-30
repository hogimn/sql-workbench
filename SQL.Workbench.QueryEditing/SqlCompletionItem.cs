namespace SqlWorkbench.QueryEditing;

public sealed record SqlCompletionItem(string Text, string Insertion, string Detail, double Priority = 0,
    string? Display = null, int CaretFromEnd = 0);
