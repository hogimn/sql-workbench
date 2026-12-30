namespace SqlWorkbench.Workspace;

internal enum WorkspaceConflictAction
{
    SaveRecoveryCopy,
    CloseWithoutSaving,
    Cancel
}

internal enum WorkspaceSaveOutcome
{
    Saved,
    RecoveryCopySaved,
    ClosedWithoutSaving,
    Cancelled,
    Failed
}

internal sealed record WorkspaceSaveResult(WorkspaceSaveOutcome Outcome, string? Message)
{
    public bool MayContinue => Outcome is WorkspaceSaveOutcome.Saved
        or WorkspaceSaveOutcome.RecoveryCopySaved
        or WorkspaceSaveOutcome.ClosedWithoutSaving;
}

internal interface IWorkspaceConflictInteraction
{
    WorkspaceConflictAction ChooseConflictAction();
    string? ChooseRecoveryFile();
}

internal sealed class WorkspaceCoordinator(
    WorkspaceStore store,
    IWorkspaceConflictInteraction conflictInteraction)
{
    public WorkspaceSession Session { get; } = new();

    public WorkspaceState Load()
    {
        try
        {
            WorkspaceState state = store.Load();
            Session.Restore(state);
            return state;
        }
        catch
        {
            store.PreventOverwrite();
            throw;
        }
    }

    public WorkspaceSaveResult Save(WorkspaceState state, bool closingWindow)
    {
        try
        {
            store.Save(state);
            return new WorkspaceSaveResult(WorkspaceSaveOutcome.Saved, null);
        }
        catch (WorkspaceConflictException error)
        {
            return ResolveConflict(state, closingWindow, error);
        }
        catch (Exception error)
        {
            return new WorkspaceSaveResult(
                WorkspaceSaveOutcome.Failed,
                $"Could not save the workspace. {error.Message}");
        }
    }

    private WorkspaceSaveResult ResolveConflict(
        WorkspaceState state,
        bool closingWindow,
        WorkspaceConflictException conflict)
    {
        if (closingWindow)
        {
            WorkspaceConflictAction action = conflictInteraction.ChooseConflictAction();
            if (action == WorkspaceConflictAction.CloseWithoutSaving)
            {
                return new WorkspaceSaveResult(WorkspaceSaveOutcome.ClosedWithoutSaving, null);
            }
            if (action == WorkspaceConflictAction.Cancel)
            {
                return new WorkspaceSaveResult(WorkspaceSaveOutcome.Cancelled, conflict.Message);
            }
        }

        string? recoveryPath = conflictInteraction.ChooseRecoveryFile();
        if (recoveryPath == null)
        {
            return new WorkspaceSaveResult(WorkspaceSaveOutcome.Cancelled, conflict.Message);
        }

        try
        {
            store.SaveRecovery(recoveryPath, state);
            return new WorkspaceSaveResult(
                WorkspaceSaveOutcome.RecoveryCopySaved,
                $"Saved workspace recovery copy to {recoveryPath}.");
        }
        catch (Exception error)
        {
            return new WorkspaceSaveResult(
                WorkspaceSaveOutcome.Failed,
                $"Could not save the recovery copy. {error.Message}");
        }
    }
}
