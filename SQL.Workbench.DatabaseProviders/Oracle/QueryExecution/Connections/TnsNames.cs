using System.IO;
using System.Text.RegularExpressions;
using Oracle.ManagedDataAccess.Client;

namespace SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Connections;

public static partial class TnsNames
{
    public const string FileName = "tnsnames.ora";
    private const int IncludeDepthLimit = 3;

    public static bool IsAlias(string name) =>
        name.Length > 0 && name.All(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-' or '$');

    public static string? FindFile(string directory)
    {
        if (directory.Length > 0)
        {
            return Path.Combine(directory, FileName);
        }

        string? oracleHome = Environment.GetEnvironmentVariable("ORACLE_HOME");
        string?[] searchDirectories =
        [
            OracleConfiguration.TnsAdmin,
            Environment.CurrentDirectory,
            Environment.GetEnvironmentVariable("TNS_ADMIN"),
            string.IsNullOrWhiteSpace(oracleHome) ? null : Path.Combine(oracleHome, "network", "admin")
        ];
        return searchDirectories.Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => Path.Combine(path!, FileName)).FirstOrDefault(File.Exists);
    }

    public static string[] ReadAliases(string file)
    {
        var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ReadFile(file, 0);
        return [.. aliases.Order(StringComparer.OrdinalIgnoreCase)];

        void ReadFile(string path, int includeDepth)
        {
            path = Path.GetFullPath(path);
            if (includeDepth > IncludeDepthLimit || !visited.Add(path))
            {
                return;
            }

            var tokens = Tokens().Matches(File.ReadAllText(path)).Select(match => match.Value)
                .Where(token => !token.StartsWith('#')).ToArray();
            var names = new List<string>();
            int descriptorDepth = 0;
            for (int index = 0; index < tokens.Length; index++)
            {
                string token = tokens[index];
                if (token == "(")
                {
                    descriptorDepth++;
                }
                else if (token == ")")
                {
                    descriptorDepth = Math.Max(0, descriptorDepth - 1);
                }
                else if (descriptorDepth == 0 && token == "=" && index + 1 < tokens.Length)
                {
                    string next = tokens[index + 1];
                    if (next == "(")
                    {
                        aliases.UnionWith(names.Where(IsAlias));
                    }
                    else
                    {
                        if (names.Count == 1 && names[0].Equals("IFILE", StringComparison.OrdinalIgnoreCase))
                        {
                            string included = Path.Combine(Path.GetDirectoryName(path)!, next.Trim('"', '\''));
                            if (File.Exists(included))
                            {
                                ReadFile(included, includeDepth + 1);
                            }
                        }
                        index++;
                    }
                    names.Clear();
                }
                else if (descriptorDepth == 0)
                {
                    names.Add(token);
                }
            }
        }
    }

    [GeneratedRegex("""#[^\r\n]*|"[^"]*"|'[^']*'|[(),=]|[^\s#"'(),=]+""")]
    private static partial Regex Tokens();
}
