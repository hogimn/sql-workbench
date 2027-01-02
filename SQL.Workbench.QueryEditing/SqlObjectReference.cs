namespace SqlWorkbench.QueryEditing;

public sealed record SqlObjectReference(string Name, string? Schema = null, string? Database = null)
{
    public string Label => string.Join(".", new[] { Database, Schema, Name }
        .Where(part => !string.IsNullOrWhiteSpace(part)));

    public override string ToString() => Label;
}
