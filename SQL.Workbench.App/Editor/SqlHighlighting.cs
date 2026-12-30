using System.Windows.Media;
using System.Xml.Linq;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;

namespace SqlWorkbench.Editor;

internal static class SqlHighlighting
{
    private static readonly Dictionary<(ISqlDialect Dialect, bool Dark), IHighlightingDefinition> Definitions = [];

    public static IHighlightingDefinition Get(ISqlDialect dialect, bool dark)
    {
        if (!Definitions.TryGetValue((dialect, dark), out var definition))
        {
            definition = Load(dialect, dark);
            Definitions.Add((dialect, dark), definition);
        }
        return definition;
    }

    private static IHighlightingDefinition Load(ISqlDialect dialect, bool dark)
    {
        using var stream = typeof(SqlHighlighting).Assembly.GetManifestResourceStream("SqlWorkbench.Sql.xshd")
            ?? throw new InvalidOperationException("The SQL highlighting definition is missing.");
        var syntax = XDocument.Load(stream);
        var syntaxNamespace = syntax.Root!.Name.Namespace;
        var keywords = syntax.Descendants(syntaxNamespace + "Keywords")
            .Single(element => (string?)element.Attribute("color") == "Keyword");
        if (!dialect.HighlightsAlternativeStringQuotes)
        {
            foreach (var span in syntax.Descendants(syntaxNamespace + "Span")
                .Where(span => ((string?)span.Attribute("begin"))?.StartsWith(@"\bn?q", StringComparison.Ordinal) == true).ToArray())
            {
                span.Remove();
            }
        }
        if (dialect.HighlightsBracketedIdentifiers)
        {
            keywords.AddBeforeSelf(new XElement(syntaxNamespace + "Span", new XAttribute("color", "Identifier"),
                new XAttribute("begin", @"\["), new XAttribute("end", @"\](?!\])")));
        }
        var words = dialect.HighlightKeywords;
        keywords.Add(words.Select(word => new XElement(syntaxNamespace + "Word", word)));

        using var reader = syntax.CreateReader();
        var definition = HighlightingLoader.Load(reader, HighlightingManager.Instance);
        if (dark)
        {
            foreach (var (name, color) in new[]
            {
                ("Keyword", "#92BCFF"), ("String", "#FFA8C5"), ("Identifier", "#D1B4FF"),
                ("Comment", "#98C7A4"), ("Number", "#F5C987")
            })
            {
                definition.GetNamedColor(name)!.Foreground = new SimpleHighlightingBrush((Color)ColorConverter.ConvertFromString(color));
            }
        }
        return definition;
    }
}
