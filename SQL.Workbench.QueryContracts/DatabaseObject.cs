namespace SqlWorkbench.DatabaseProviders.Contracts;

public sealed record DatabaseObject(string Schema, string Name, string Type)
{
    public string Label => $"{Name}  ·  {Type.ToLowerInvariant()}";
}
