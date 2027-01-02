using System.Collections.ObjectModel;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.QueryEditing;

namespace SqlWorkbench.Explorer;

internal sealed class ExplorerViewModel : ViewModelBase
{
    private TabConnectionState? activeConnectionState;
    private string? selectedSchema;
    private string objectFilter = "";
    private DatabaseObject? selectedObject;
    private SqlObjectReference? selectedQueryObject;
    private DatabaseObject? selectedQueryDatabaseObject;
    private bool canPreview;
    private bool canOpenDetails;
    private string status = "";
    private IReadOnlyList<DatabaseObject> allObjects = [];
    private int objectRequestId;
    private int columnRequestId;

    public ObservableCollection<string> Schemas { get; } = [];
    public ObservableCollection<DatabaseObject> Objects { get; } = [];
    public ObservableCollection<SqlObjectReference> QueryObjects { get; } = [];
    public ObservableCollection<ColumnInfo> Columns { get; } = [];
    internal IReadOnlyList<DatabaseObject> AllObjects => allObjects;
    public string? SelectedSchema
    {
        get => selectedSchema;
        set
        {
            if (value != null && Set(ref selectedSchema, value))
            {
                activeConnectionState?.SelectedSchema = value;
                _ = LoadObjectsAsync();
            }
        }
    }
    public string ObjectFilter { get => objectFilter; set { if (Set(ref objectFilter, value)) ApplyObjectFilter(); } }
    public DatabaseObject? SelectedObject
    {
        get => selectedObject;
        set
        {
            if (Set(ref selectedObject, value))
            {
                if (value != null && selectedQueryObject != null)
                {
                    selectedQueryObject = null;
                    selectedQueryDatabaseObject = null;
                    Raise(nameof(SelectedQueryObject));
                }
                _ = LoadColumnsAsync();
            }
        }
    }
    public SqlObjectReference? SelectedQueryObject
    {
        get => selectedQueryObject;
        set
        {
            if (Set(ref selectedQueryObject, value))
            {
                selectedQueryDatabaseObject = value is null ? null : ResolveQueryObject(value);
                if (value != null && selectedObject != null)
                {
                    selectedObject = null;
                    Raise(nameof(SelectedObject));
                }
                _ = LoadColumnsAsync();
            }
        }
    }
    public bool CanPreview { get => canPreview; private set => Set(ref canPreview, value); }
    public bool CanOpenDetails { get => canOpenDetails; private set => Set(ref canOpenDetails, value); }
    public string Status { get => status; private set => Set(ref status, value); }
    public bool HasQueryObjects => QueryObjects.Count > 0;
    public RelayCommand PreviewCommand { get; }
    public RelayCommand OpenDetailsCommand { get; }
    public event Action<TabConnection, DatabaseObject>? PreviewRequested;
    public event Action<TabConnection, DatabaseObject>? OpenDetailsRequested;

    public ExplorerViewModel()
    {
        PreviewCommand = new RelayCommand(PreviewSelectedObject, () => CanPreview);
        OpenDetailsCommand = new RelayCommand(OpenSelectedObjectDetails, () => CanOpenDetails);
    }

    public async Task RefreshAsync(TabConnectionState? connectionState)
    {
        if (!ReferenceEquals(activeConnectionState, connectionState))
        {
            activeConnectionState?.UnsubscribeFromLastExecutedObjectReferences(OnLastExecutedObjectReferencesChanged);
            connectionState?.SubscribeToLastExecutedObjectReferences(OnLastExecutedObjectReferencesChanged);
        }
        activeConnectionState = connectionState;
        int request = ++objectRequestId;
        ++columnRequestId;
        Schemas.Clear();
        allObjects = [];
        Objects.Clear();
        Columns.Clear();
        ClearSelectedObject();
        ClearSelectedSchema();
        SetQueryObjects(connectionState?.LastExecutedObjectReferences ?? []);
        UpdateObjectCommands(null);

        if (connectionState?.Current is not { } connection)
        {
            Status = connectionState?.Profile == null ? "Choose a connection for this tab." : "This tab is disconnected.";
            return;
        }

        Status = "Connected.";
        try
        {
            var schemas = connectionState.Schemas ?? await DatabaseMetadataRequest.RunAsync(connectionState,
                () => connection.Database.Metadata.ReadSchemasAsync(connection.ConnectionString));
            if (ReferenceEquals(connectionState.Current, connection))
            {
                connectionState.Schemas = schemas;
            }
            if (request != objectRequestId)
            {
                return;
            }

            foreach (var schema in schemas)
            {
                Schemas.Add(schema);
            }
            string preferred = connectionState.SelectedSchema ?? connection.DefaultSchema;
            string upperSchema = preferred.ToUpperInvariant();
            string? selected = schemas.FirstOrDefault(owner => owner == preferred)
                ?? schemas.FirstOrDefault(owner => owner == upperSchema)
                ?? (schemas.Count > 0 ? schemas[0] : null);
            selectedSchema = selected;
            Raise(nameof(SelectedSchema));
            if (selected != null)
            {
                connectionState.SelectedSchema = selected;
                await LoadObjectsAsync();
            }
        }
        catch (Exception error)
        {
            if (request == objectRequestId)
            {
                Status = error.Message;
            }
        }
    }

    private async Task LoadObjectsAsync()
    {
        int request = ++objectRequestId;
        allObjects = [];
        Objects.Clear();
        if (selectedQueryDatabaseObject == null)
        {
            Columns.Clear();
        }
        ClearSelectedObject();
        var connectionState = activeConnectionState;
        UpdateObjectCommands(connectionState?.Current);
        if (connectionState?.Current is not { } connection || SelectedSchema is not { } schema)
        {
            return;
        }

        connectionState.SelectedSchema = schema;
        try
        {
            var objects = await DatabaseMetadataRequest.RunAsync(connectionState,
                () => connection.Database.Metadata.ReadObjectsAsync(connection.ConnectionString, schema));
            if (request == objectRequestId)
            {
                allObjects = objects;
                ApplyObjectFilter();
            }
        }
        catch (Exception error)
        {
            if (request == objectRequestId)
            {
                Status = error.Message;
            }
        }
    }

    private void ApplyObjectFilter()
    {
        Objects.Clear();
        foreach (var item in allObjects.Where(item => item.Name.Contains(ObjectFilter, StringComparison.OrdinalIgnoreCase)))
        {
            Objects.Add(item);
        }
        if (SelectedObject != null && !Objects.Contains(SelectedObject))
        {
            SelectedObject = null;
        }
    }

    private void OnLastExecutedObjectReferencesChanged(TabConnectionState connectionState)
    {
        if (ReferenceEquals(activeConnectionState, connectionState))
        {
            SetQueryObjects(connectionState.LastExecutedObjectReferences);
        }
    }

    private void SetQueryObjects(IReadOnlyList<SqlObjectReference> references)
    {
        SelectedQueryObject = null;
        QueryObjects.Clear();
        foreach (SqlObjectReference reference in references)
        {
            QueryObjects.Add(reference);
        }
        Raise(nameof(HasQueryObjects));
    }

    private void ClearSelectedObject()
    {
        if (selectedObject != null)
        {
            selectedObject = null;
            Raise(nameof(SelectedObject));
        }
    }

    private void ClearSelectedSchema()
    {
        if (selectedSchema != null)
        {
            selectedSchema = null;
            Raise(nameof(SelectedSchema));
        }
    }

    private async Task LoadColumnsAsync()
    {
        int request = ++columnRequestId;
        Columns.Clear();
        var connectionState = activeConnectionState;
        var connection = connectionState?.Current;
        DatabaseObject? selectedItem = selectedQueryDatabaseObject ?? SelectedObject;
        UpdateObjectCommands(connection != null && selectedItem != null ? connection : null);
        if (connectionState == null || connection == null || selectedItem is not { } item)
        {
            return;
        }

        try
        {
            var columns = await DatabaseMetadataRequest.RunAsync(connectionState, () => connection.ReadColumnsAsync(item));
            if (request == columnRequestId)
            {
                foreach (var column in columns)
                {
                    Columns.Add(column);
                }
            }
        }
        catch (Exception error)
        {
            if (request == columnRequestId)
            {
                Status = error.Message;
            }
        }
    }

    private DatabaseObject ResolveQueryObject(SqlObjectReference reference)
    {
        string schema = reference.Schema ?? activeConnectionState?.Current?.DefaultSchema ?? SelectedSchema ?? "";
        return allObjects.FirstOrDefault(item =>
                string.Equals(item.Schema, schema, StringComparison.OrdinalIgnoreCase)
                && string.Equals(item.Name, reference.Name, StringComparison.OrdinalIgnoreCase))
            ?? new DatabaseObject(schema, reference.Name, "TABLE");
    }

    private void PreviewSelectedObject()
    {
        if (activeConnectionState?.Current is { } connection && (selectedQueryDatabaseObject ?? SelectedObject) is { } item)
        {
            PreviewRequested?.Invoke(connection, item);
        }
    }

    private void OpenSelectedObjectDetails()
    {
        if (activeConnectionState?.Current is { } connection && (selectedQueryDatabaseObject ?? SelectedObject) is { } item)
        {
            OpenDetailsRequested?.Invoke(connection, item);
        }
    }

    private void UpdateObjectCommands(TabConnection? connection)
    {
        CanPreview = CanOpenDetails = connection != null && (selectedQueryDatabaseObject ?? SelectedObject) != null;
        PreviewCommand.NotifyCanExecuteChanged();
        OpenDetailsCommand.NotifyCanExecuteChanged();
    }

}
