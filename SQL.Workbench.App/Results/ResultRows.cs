using System.Collections;
using System.ComponentModel;
using System.Data;
using System.Globalization;

namespace SqlWorkbench.Results;

internal static class ResultRows
{
    public sealed class Order
    {
        private readonly IReadOnlyList<DataRowView> rows;
        private readonly Dictionary<DataRowView, int> positions;

        public Order(IReadOnlyList<DataRowView> rows)
        {
            this.rows = rows;
            positions = new Dictionary<DataRowView, int>(rows.Count, ReferenceEqualityComparer.Instance);
            for (int index = 0; index < rows.Count; index++)
            {
                positions.Add(rows[index], index);
            }
        }

        public DataRowView? NeighborOf(DataRowView row, int offset)
        {
            return positions.TryGetValue(row, out int index) && index + offset >= 0 && index + offset < rows.Count
                ? rows[index + offset]
                : null;
        }
    }

    public static bool ValuesDiffer(object? previous, object? current) =>
        !StructuralComparisons.StructuralEqualityComparer.Equals(previous, current);

    public static IReadOnlySet<int> FindDiffColumns(IReadOnlyList<DataRowView> rows, int columnCount)
    {
        var visible = new HashSet<int>();
        if (columnCount > 0)
        {
            visible.Add(0); // Keep the first result column for row context.
        }
        for (int column = 1; column < columnCount; column++)
        {
            for (int index = 1; index < rows.Count; index++)
            {
                if (ValuesDiffer(rows[index - 1][column], rows[index][column]))
                {
                    visible.Add(column);
                    break;
                }
            }
        }
        return visible;
    }

    public static IReadOnlyList<DataRowView> Query(DataView rows, string filter, int? sortColumn,
        ListSortDirection sortDirection)
    {
        IEnumerable<DataRowView> visible = rows.Cast<DataRowView>();
        string search = filter.Trim();
        if (search.Length > 0)
        {
            int columnCount = rows.Table?.Columns.Count ?? 0;
            visible = visible.Where(row => ContainsText(row, search, columnCount));
        }

        if (sortColumn is int column)
        {
            var comparer = Comparer<object>.Create(CompareValues);
            visible = sortDirection == ListSortDirection.Ascending
                ? visible.OrderBy(row => row[column], comparer)
                : visible.OrderByDescending(row => row[column], comparer);
        }

        return [.. visible];
    }

    private static bool ContainsText(DataRowView row, string search, int columnCount)
    {
        for (int column = 0; column < columnCount; column++)
        {
            if (CellContainsText(row, column, search))
            {
                return true;
            }
        }
        return false;
    }

    public static bool CellContainsText(DataRowView row, int column, string search) =>
        DisplayValue(row[column]).Contains(search, StringComparison.CurrentCultureIgnoreCase);

    internal static string DisplayValue(object? value) =>
        value is null or DBNull ? "" : Convert.ToString(value, CultureInfo.CurrentCulture) ?? "";

    private static int CompareValues(object? left, object? right)
    {
        if (left is null or DBNull)
        {
            return right is null or DBNull ? 0 : -1;
        }
        if (right is null or DBNull)
        {
            return 1;
        }
        if (left is string leftText && right is string rightText)
        {
            return StringComparer.CurrentCultureIgnoreCase.Compare(leftText, rightText);
        }
        if (left is IComparable comparable && left.GetType() == right.GetType())
        {
            return comparable.CompareTo(right);
        }
        return StringComparer.CurrentCultureIgnoreCase.Compare(DisplayValue(left), DisplayValue(right));
    }
}
