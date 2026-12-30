namespace SqlWorkbench.Editor;

internal interface IEditorTabCloseInteraction
{
    Task<bool> CanCloseAsync(EditorTab editor);
    void Select(EditorTab editor);
    void ShowStatus(string message);
}

internal sealed class EditorTabCloseCoordinator(IEditorTabCloseInteraction interaction)
{
    public bool IsClosing { get; private set; }

    public async Task<IReadOnlyList<EditorTabViewModel>> CloseAsync(
        IReadOnlyList<EditorTab> editors,
        EditorTab? keep = null)
    {
        var closedTabs = new List<EditorTabViewModel>();
        if (IsClosing || editors.Count == 0)
        {
            return closedTabs;
        }
        if (editors.Any(editor => editor.ExecutionState.IsBusy))
        {
            interaction.ShowStatus("Finish or cancel active work before closing these tabs.");
            return closedTabs;
        }

        IsClosing = true;
        try
        {
            foreach (EditorTab editor in editors)
            {
                if (editor.ExecutionState.IsBusy || !await interaction.CanCloseAsync(editor))
                {
                    interaction.Select(editor);
                    return closedTabs;
                }

                editor.ExecutionState.Dispose();
                if (editor.ViewModel is { } viewModel)
                {
                    closedTabs.Add(viewModel);
                }
            }

            if (keep != null)
            {
                interaction.Select(keep);
            }

            return closedTabs;
        }
        finally
        {
            IsClosing = false;
        }
    }
}
