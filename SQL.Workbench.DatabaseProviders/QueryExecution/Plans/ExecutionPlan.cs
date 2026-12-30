using System.Globalization;

namespace SqlWorkbench.DatabaseProviders.QueryExecution.Plans;

public sealed record ExecutionPlan(IReadOnlyList<ExecutionPlanStep> Roots, string Text, bool IsActual = false);

public sealed record ExecutionPlanStep(int Id, int? ParentId, string Operation, string? Options,
    string? Owner, string? ObjectName, decimal? Rows, decimal? Cost, string? AccessPredicate, string? FilterPredicate,
    decimal? ActualRows = null, decimal? Buffers = null, bool IsActual = false)
{
    public List<ExecutionPlanStep> Children { get; } = [];
    public string OperationLabel => string.IsNullOrEmpty(Options) ? Operation : $"{Operation} {Options}";
    public string ObjectLabel => ObjectName == null ? "" : Owner == null ? ObjectName : $"{Owner}.{ObjectName}";
    public string Summary => $"{Id}  {OperationLabel}" + (ObjectLabel.Length == 0 ? "" : $"  ·  {ObjectLabel}");
    public string Statistics => $"E-Rows {Rows?.ToString("N0", CultureInfo.CurrentCulture) ?? "—"}" + (IsActual
        ? $"   A-Rows {ActualRows?.ToString("N0", CultureInfo.CurrentCulture) ?? "—"}" +
            (Buffers is decimal buffers ? $"   Buffers {buffers:N0}" : "")
        : $"   Cost {Cost?.ToString("0.####", CultureInfo.CurrentCulture) ?? "—"}");
}
