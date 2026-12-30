namespace SqlWorkbench.Editor;

internal sealed class EditorTabViewModel : ViewModelBase
{
    private readonly TabConnectionState database;
    private readonly ScriptDocumentState document;
    private string sqlText;

    public AsyncRelayCommand RunCommand { get; }
    public AsyncRelayCommand RunWithStatsCommand { get; }
    public AsyncRelayCommand RunScriptCommand { get; }
    public RelayCommand FormatCommand { get; }
    public AsyncRelayCommand ExplainCommand { get; }
    public RelayCommand CancelCommand { get; }
    public AsyncRelayCommand CommitCommand { get; }
    public AsyncRelayCommand RollbackCommand { get; }
    public AsyncRelayCommand ExportCommand { get; }
    public AsyncRelayCommand ExportFullCommand { get; }
    public AsyncRelayCommand FetchNextCommand { get; }
    public AsyncRelayCommand FetchAllCommand { get; }

    public bool CanRun => database.ReadyConnection != null;
    public bool IsRunning => database.Execution.IsRunning;
    public bool CanCancel => database.Execution.CanCancel;
    public bool CanEdit => !database.Execution.IsBusy;
    public bool CanFinishTransaction => database.Execution.HasPendingChanges && CanEdit;
    public string SqlText => sqlText;
    public string Title => document.Title;
    public string? FilePath => document.Path;
    public DateTime? FileLastWriteTime => document.LastWriteTime;
    public string? CustomTitle => document.CustomTitle;
    public bool IsModified => document.HasUnsavedChanges(sqlText);

    public EditorTabViewModel(
        IEditorTabActions actions,
        TabConnectionState database,
        string initialSql = "",
        string defaultTitle = "SQL")
    {
        this.database = database;
        sqlText = initialSql;
        document = new ScriptDocumentState(initialSql, defaultTitle);
        RunCommand = new AsyncRelayCommand(() => actions.RunAsync(SqlRunMode.Statement), () => CanRun);
        RunWithStatsCommand = new AsyncRelayCommand(() => actions.RunAsync(SqlRunMode.StatementWithStatistics), () => CanRun);
        RunScriptCommand = new AsyncRelayCommand(() => actions.RunAsync(SqlRunMode.Script), () => CanRun);
        FormatCommand = new RelayCommand(actions.Format, () => CanEdit);
        ExplainCommand = new AsyncRelayCommand(actions.ExplainAsync, () => CanRun);
        CancelCommand = new RelayCommand(actions.Cancel, () => CanCancel);
        CommitCommand = new AsyncRelayCommand(() => actions.FinishTransactionAsync(commit: true), () => CanFinishTransaction);
        RollbackCommand = new AsyncRelayCommand(() => actions.FinishTransactionAsync(commit: false), () => CanFinishTransaction);
        ExportCommand = new AsyncRelayCommand(actions.ExportAsync);
        ExportFullCommand = new AsyncRelayCommand(actions.ExportFullAsync);
        FetchNextCommand = new AsyncRelayCommand(actions.FetchNextAsync);
        FetchAllCommand = new AsyncRelayCommand(actions.FetchAllAsync);
        database.Execution.Changed += Refresh;
    }

    public void UpdateSqlText(string text)
    {
        if (Set(ref sqlText, text))
        {
            Raise(nameof(IsModified));
        }
    }

    public void SetScriptFile(string? path, DateTime? lastWriteTime, string? savedSql)
    {
        document.SetFile(path, lastWriteTime, savedSql);
        RaiseDocumentProperties();
    }

    public void SetCustomTitle(string? title)
    {
        document.SetCustomTitle(title);
        Raise(nameof(Title));
        Raise(nameof(CustomTitle));
    }

    public void SetDefaultTitle(string title)
    {
        document.SetDefaultTitle(title);
        Raise(nameof(Title));
    }

    private void RaiseDocumentProperties()
    {
        Raise(nameof(Title));
        Raise(nameof(FilePath));
        Raise(nameof(FileLastWriteTime));
        Raise(nameof(CustomTitle));
        Raise(nameof(IsModified));
    }

    public void Refresh()
    {
        Raise(nameof(CanRun));
        Raise(nameof(IsRunning));
        Raise(nameof(CanCancel));
        Raise(nameof(CanEdit));
        Raise(nameof(CanFinishTransaction));
        RunCommand.NotifyCanExecuteChanged();
        RunWithStatsCommand.NotifyCanExecuteChanged();
        RunScriptCommand.NotifyCanExecuteChanged();
        FormatCommand.NotifyCanExecuteChanged();
        ExplainCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        CommitCommand.NotifyCanExecuteChanged();
        RollbackCommand.NotifyCanExecuteChanged();
    }
}
