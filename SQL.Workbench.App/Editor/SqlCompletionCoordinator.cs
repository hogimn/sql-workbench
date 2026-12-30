using System.Windows.Controls;
using SqlWorkbench.Explorer;
using ICSharpCode.AvalonEdit.CodeCompletion;

namespace SqlWorkbench.Editor;

internal sealed class SqlCompletionCoordinator(IEditorTabViewHost editorTabs, ExplorerViewModel explorer)
{
    public async Task ShowAsync(EditorTab editor, bool automatic = false)
    {
        string text = editor.Sql.Text;
        int caret = editor.Sql.CaretOffset;
        TabConnection? connection = editor.Database.Current;
        string? schema = editor.Database.SelectedSchema;
        var database = editor.Database.Provider;
        var dialect = editor.Database.Dialect;
        string? defaultSchema = connection?.DefaultSchema;
        SqlCompletionContext? context = dialect.GetCompletionContext(text, caret, defaultSchema);
        if (context == null || (automatic && context.Qualifier == null))
        {
            return;
        }

        int request = ++editor.CompletionRequestId;
        try
        {
            var tables = explorer.AllObjects;
            var items = connection == null
                ? await CompletionSuggestions.FindAsync(context, dialect, database.Metadata, null, schema, [], tables)
                : await DatabaseMetadataRequest.RunAsync(editor.Database, async () =>
                {
                    var schemas = editor.Database.Schemas ??
                        await database.Metadata.ReadSchemasAsync(connection.ConnectionString);
                    if (ReferenceEquals(connection, editor.Database.Current))
                    {
                        editor.Database.Schemas ??= schemas;
                    }
                    var objectSchema = schema ?? schemas.FirstOrDefault(name =>
                        dialect.IdentifierComparer.Equals(name, defaultSchema)) ?? schemas.FirstOrDefault() ?? defaultSchema;
                    return await CompletionSuggestions.FindAsync(context, dialect, database.Metadata, connection,
                        objectSchema, schemas, tables);
                });
            if (IsOutdated(editor, request, connection, schema, text, caret))
            {
                return;
            }

            if (items.Count == 0)
            {
                if (!automatic)
                {
                    editor.Results.Feedback = "No SQL completions found.";
                }
                return;
            }

            ShowPopup(editor, context, items);
        }
        catch (Exception error)
        {
            if (!automatic && editor.CompletionRequestId == request && editorTabs.SelectedEditor == editor)
            {
                editor.Results.Feedback = error.Message;
            }
        }
    }

    private bool IsOutdated(EditorTab editor, int request, TabConnection? connection, string? schema,
        string text, int caret) =>
        editor.CompletionRequestId != request || editorTabs.SelectedEditor != editor ||
        !ReferenceEquals(connection, editor.Database.Current) || schema != editor.Database.SelectedSchema ||
        !editor.Sql.IsKeyboardFocusWithin || editor.Sql.Text != text || editor.Sql.CaretOffset != caret;

    private static void ShowPopup(EditorTab editor, SqlCompletionContext context,
        IReadOnlyList<SqlCompletionItem> items)
    {
        editor.Completion?.Close();
        var popup = new CompletionWindow(editor.Sql.TextArea)
        {
            StartOffset = context.Start,
            EndOffset = context.End,
            CloseWhenCaretAtBeginning = false
        };
        popup.SetResourceReference(Control.BackgroundProperty, "WorkbenchSurface");
        popup.SetResourceReference(Control.ForegroundProperty, "WorkbenchText");
        popup.CompletionList.SetResourceReference(Control.BackgroundProperty, "WorkbenchSurface");
        popup.CompletionList.SetResourceReference(Control.ForegroundProperty, "WorkbenchText");
        editor.Completion = popup;
        popup.Closed += (_, _) => editor.Completion = null;
        foreach (SqlCompletionItem item in items)
        {
            popup.CompletionList.CompletionData.Add(new AvalonCompletionItem(
                context.InsertLeadingSpace ? item with { Insertion = " " + item.Insertion } : item));
        }
        popup.Show();
        popup.CompletionList.SelectItem(context.Prefix);
    }
}
