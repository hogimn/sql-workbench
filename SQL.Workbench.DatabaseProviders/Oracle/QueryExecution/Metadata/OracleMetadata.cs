using System.Data.Common;
using Oracle.ManagedDataAccess.Client;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;

namespace SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Metadata;

public sealed class OracleMetadata : IDatabaseMetadata
{
    private readonly Func<string, DbConnection> createConnection;

    public OracleMetadata() : this(connectionString => new OracleConnection(connectionString))
    {
    }

    internal OracleMetadata(Func<string, DbConnection> createConnection) => this.createConnection = createConnection;

    public bool SupportsConstraints => true;
    public bool SupportsIndexes => true;

    public Task<List<string>> ReadSchemasAsync(string connectionString) => ReadAsync(connectionString,
        "SELECT DISTINCT owner FROM all_objects WHERE object_type IN ('TABLE','VIEW') ORDER BY owner", reader => reader.GetString(0));

    public Task<List<DatabaseObject>> ReadObjectsAsync(string connectionString, string schema) => ReadAsync(connectionString,
        "SELECT object_name, object_type FROM all_objects WHERE owner = :owner AND object_type IN ('TABLE','VIEW') ORDER BY object_name",
        reader => new DatabaseObject(schema, reader.GetString(0), reader.GetString(1)), ("owner", schema));

    public Task<List<ColumnInfo>> ReadColumnsAsync(string connectionString, DatabaseObject item) =>
        ReadAsync(connectionString,
            """
            SELECT column_name, data_type, nullable,
                   CASE WHEN char_used IS NOT NULL THEN char_length END,
                   data_precision, data_scale, data_type_owner
            FROM all_tab_columns
            WHERE owner = :owner AND table_name = :name
            ORDER BY column_id
            """,
            reader => new ColumnInfo(reader.GetString(0), reader.GetString(1), reader.GetString(2),
                reader.GetInt32OrNull(3), reader.GetInt32OrNull(4), reader.GetInt32OrNull(5), reader.GetStringOrNull(6)),
            ("owner", item.Schema), ("name", item.Name));

    public Task<List<ConstraintInfo>> ReadConstraintsAsync(string connectionString, DatabaseObject item) =>
        ReadAsync(connectionString,
            """
            SELECT c.constraint_name,
                   CASE c.constraint_type
                       WHEN 'P' THEN 'Primary key'
                       WHEN 'U' THEN 'Unique'
                       WHEN 'R' THEN 'Foreign key'
                       WHEN 'C' THEN 'Check'
                       ELSE c.constraint_type
                   END,
                   cc.column_name, cc.position, c.status, c.r_owner, c.r_constraint_name
            FROM all_constraints c
            LEFT JOIN all_cons_columns cc
                ON cc.owner = c.owner AND cc.constraint_name = c.constraint_name AND cc.table_name = c.table_name
            WHERE c.owner = :owner AND c.table_name = :name
            ORDER BY c.constraint_name, cc.position, cc.column_name
            """,
            reader => new ConstraintInfo(reader.GetString(0), reader.GetString(1), reader.GetStringOrNull(2),
                reader.GetInt32OrNull(3), reader.GetString(4), reader.GetStringOrNull(5), reader.GetStringOrNull(6)),
            ("owner", item.Schema), ("name", item.Name));

    public Task<List<IndexInfo>> ReadIndexesAsync(string connectionString, DatabaseObject item) =>
        ReadAsync(connectionString,
            """
            SELECT i.index_name, i.index_type, i.uniqueness, ic.column_name, ic.column_position, ic.descend
            FROM all_indexes i
            LEFT JOIN all_ind_columns ic
                ON ic.index_owner = i.owner AND ic.index_name = i.index_name
                AND ic.table_owner = i.table_owner AND ic.table_name = i.table_name
            WHERE i.table_owner = :owner AND i.table_name = :name
            ORDER BY i.index_name, ic.column_position
            """,
            reader => new IndexInfo(reader.GetString(0), reader.GetString(1), reader.GetString(2),
                reader.GetStringOrNull(3), reader.GetInt32OrNull(4), reader.GetStringOrNull(5)),
            ("owner", item.Schema), ("name", item.Name));

    public Task<List<DatabaseObject>> FindCompletionObjectsAsync(string connectionString, string schema, string prefix) =>
        ReadAsync(connectionString,
            """
            SELECT owner, object_name, object_type
            FROM all_objects
            WHERE owner = :owner
              AND object_type IN ('TABLE', 'VIEW', 'MATERIALIZED VIEW', 'SYNONYM', 'SEQUENCE', 'TYPE',
                                  'FUNCTION')
              AND (:prefix IS NULL OR SUBSTR(UPPER(object_name), 1, LENGTH(:prefix)) = UPPER(:prefix))
            ORDER BY object_name, object_type
            FETCH FIRST 100 ROWS ONLY
            """,
            reader => new DatabaseObject(reader.GetString(0), reader.GetString(1), reader.GetString(2)),
            ("owner", schema), ("prefix", prefix));

    public Task<List<(string Name, string Left, string Right)>> FindJoinColumnsAsync(
        string connectionString, DatabaseObject left, DatabaseObject right) =>
        ReadAsync(connectionString,
            """
            SELECT fk.owner || '.' || fk.constraint_name,
                   CASE WHEN fk.owner = :left_owner AND fk.table_name = :left_name
                        THEN child.column_name ELSE parent.column_name END,
                   CASE WHEN fk.owner = :left_owner AND fk.table_name = :left_name
                        THEN parent.column_name ELSE child.column_name END
            FROM all_constraints fk
            JOIN all_constraints pk ON pk.owner = fk.r_owner AND pk.constraint_name = fk.r_constraint_name
            JOIN all_cons_columns child ON child.owner = fk.owner AND child.constraint_name = fk.constraint_name
            JOIN all_cons_columns parent ON parent.owner = pk.owner AND parent.constraint_name = pk.constraint_name
                                       AND parent.position = child.position
            WHERE fk.constraint_type = 'R'
              AND ((fk.owner = :left_owner AND fk.table_name = :left_name AND pk.owner = :right_owner AND pk.table_name = :right_name)
                OR (fk.owner = :right_owner AND fk.table_name = :right_name AND pk.owner = :left_owner AND pk.table_name = :left_name))
            ORDER BY fk.owner, fk.constraint_name, child.position
            """,
            reader => (reader.GetString(0), reader.GetString(1), reader.GetString(2)),
            ("left_owner", left.Schema), ("left_name", left.Name), ("right_owner", right.Schema), ("right_name", right.Name));

    public Task<List<DatabaseTypeMember>> ReadTypeMembersAsync(string connectionString, string typeOwner, string typeName) =>
        ReadAsync(connectionString,
            """
            SELECT attr_name, attr_type_name
            FROM all_type_attrs
            WHERE owner = :owner AND type_name = :type
            ORDER BY attr_no
            """,
            reader => new DatabaseTypeMember(reader.GetString(0), reader.GetString(1)),
            ("owner", typeOwner), ("type", typeName));

    private async Task<List<T>> ReadAsync<T>(string connectionString, string sql,
        Func<DbDataReader, T> readRow, params (string Name, string Value)[] parameters)
    {
        using var connection = createConnection(connectionString);
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        if (command is OracleCommand oracleCommand)
        {
            oracleCommand.BindByName = true;
        }
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            if (parameter is OracleParameter oracleParameter)
            {
                oracleParameter.OracleDbType = OracleDbType.Varchar2;
            }
            else
            {
                parameter.DbType = System.Data.DbType.String;
            }
            command.Parameters.Add(parameter);
        }
        using var reader = await command.ExecuteReaderAsync();
        return await QueryResultReader.ReadAllAsync(reader, readRow);
    }

}
