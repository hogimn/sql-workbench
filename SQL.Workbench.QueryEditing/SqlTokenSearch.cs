namespace SqlWorkbench.QueryEditing;

internal static class SqlTokenSearch
{
    public static int FindClosingParenthesis(SqlToken[] tokens, int open)
    {
        int depth = 0;
        for (int i = open; i < tokens.Length; i++)
        {
            if (tokens[i].Text == "(")
            {
                depth++;
            }
            else if (tokens[i].Text == ")" && --depth == 0)
            {
                return i;
            }
        }
        return -1;
    }

    public static bool IsWord(SqlToken[] tokens, int index, string value) =>
        index >= 0 && index < tokens.Length && tokens[index].Text.Equals(value, StringComparison.OrdinalIgnoreCase);
}
