using System.Data;
using System.Data.Common;
using Microsoft.Data.SqlClient;

namespace SqlWorkbench.DatabaseProviders.SqlServer.QueryExecution.Metadata;

public sealed class SqlServerMetadata : IDatabaseMetadata
{
    private readonly Func<string, DbConnection> createConnection;

    public SqlServerMetadata() : this(connectionString => new SqlConnection(connectionString))
    {
    }

    internal SqlServerMetadata(Func<string, DbConnection> createConnection) => this.createConnection = createConnection;

    public bool SupportsConstraints => true;
    public bool SupportsIndexes => true;

    public Task<List<string>> ReadSchemasAsync(string connectionString) => ReadAsync(connectionString,
        """
        SELECT DISTINCT s.name
        FROM sys.objects AS o
        JOIN sys.schemas AS s ON s.schema_id = o.schema_id
        WHERE o.type IN ('U', 'V') AND o.is_ms_shipped = 0
        ORDER BY s.name
        """, reader => reader.GetString(0));

    public Task<List<DatabaseObject>> ReadObjectsAsync(string connectionString, string schema) =>
        ReadObjectsAsync(connectionString, schema, "");

    public Task<List<DatabaseObject>> FindCompletionObjectsAsync(string connectionString, string schema, string prefix) =>
        ReadObjectsAsync(connectionString, schema, prefix);

    private Task<List<DatabaseObject>> ReadObjectsAsync(string connectionString, string schema, string prefix) =>
        ReadAsync(connectionString,
        """
        SELECT o.name, CASE WHEN o.type = 'U' THEN 'TABLE' ELSE 'VIEW' END
        FROM sys.objects AS o
        JOIN sys.schemas AS s ON s.schema_id = o.schema_id
        WHERE s.name = @schema AND o.type IN ('U', 'V') AND o.is_ms_shipped = 0
          AND (@prefix = N'' OR LEFT(o.name, LEN(@prefix)) = @prefix)
        ORDER BY o.name
        """, reader => new DatabaseObject(schema, reader.GetString(0), reader.GetString(1)),
        ("@schema", schema), ("@prefix", prefix));

    public Task<List<ColumnInfo>> ReadColumnsAsync(string connectionString, DatabaseObject item) => ReadAsync(connectionString,
        """
        SELECT COLUMN_NAME, DATA_TYPE, IS_NULLABLE, CHARACTER_MAXIMUM_LENGTH,
               CONVERT(int, NUMERIC_PRECISION), CONVERT(int, NUMERIC_SCALE)
        FROM INFORMATION_SCHEMA.COLUMNS
        WHERE OBJECT_ID(QUOTENAME(TABLE_SCHEMA) + '.' + QUOTENAME(TABLE_NAME)) =
              OBJECT_ID(CASE WHEN @schema = '' THEN QUOTENAME(@name)
                             ELSE QUOTENAME(@schema) + '.' + QUOTENAME(@name) END)
        ORDER BY ORDINAL_POSITION
        """, reader => new ColumnInfo(reader.GetString(0), reader.GetString(1), reader.GetString(2),
            reader.GetInt32OrNull(3), reader.GetInt32OrNull(4), reader.GetInt32OrNull(5), null),
        ("@schema", item.Schema), ("@name", item.Name));

    public Task<List<(string Name, string Left, string Right)>> FindJoinColumnsAsync(
        string connectionString, DatabaseObject left, DatabaseObject right) => ReadAsync(connectionString,
        """
        SELECT fk.name,
               CASE WHEN fk.parent_object_id = ids.left_id THEN parent_column.name ELSE referenced_column.name END,
               CASE WHEN fk.parent_object_id = ids.left_id THEN referenced_column.name ELSE parent_column.name END
        FROM sys.foreign_keys AS fk
        JOIN sys.foreign_key_columns AS link ON link.constraint_object_id = fk.object_id
        JOIN sys.columns AS parent_column ON parent_column.object_id = link.parent_object_id AND parent_column.column_id = link.parent_column_id
        JOIN sys.columns AS referenced_column ON referenced_column.object_id = link.referenced_object_id AND referenced_column.column_id = link.referenced_column_id
        CROSS JOIN
        (
            SELECT OBJECT_ID(QUOTENAME(@left_schema) + N'.' + QUOTENAME(@left_name)) AS left_id,
                   OBJECT_ID(QUOTENAME(@right_schema) + N'.' + QUOTENAME(@right_name)) AS right_id
        ) AS ids
        WHERE (fk.parent_object_id = ids.left_id AND fk.referenced_object_id = ids.right_id)
           OR (fk.parent_object_id = ids.right_id AND fk.referenced_object_id = ids.left_id)
        ORDER BY fk.object_id, link.constraint_column_id
        """, reader => (reader.GetString(0), reader.GetString(1), reader.GetString(2)),
        ("@left_schema", left.Schema), ("@left_name", left.Name),
        ("@right_schema", right.Schema), ("@right_name", right.Name));

    public Task<List<ConstraintInfo>> ReadConstraintsAsync(string connectionString, DatabaseObject item) =>
        ReadAsync(connectionString,
            """
            SELECT constraint_name, constraint_type, column_name, position, status,
                   referenced_owner, referenced_constraint
            FROM
            (
                SELECT fk.name AS constraint_name, N'Foreign key' AS constraint_type,
                       parent_column.name AS column_name, CONVERT(int, link.constraint_column_id) AS position,
                       CASE WHEN fk.is_disabled = 1 THEN N'Disabled' ELSE N'Enabled' END AS status,
                       referenced_schema.name AS referenced_owner, referenced_index.name AS referenced_constraint
                FROM sys.foreign_keys AS fk
                JOIN sys.foreign_key_columns AS link ON link.constraint_object_id = fk.object_id
                JOIN sys.columns AS parent_column
                  ON parent_column.object_id = link.parent_object_id AND parent_column.column_id = link.parent_column_id
                JOIN sys.objects AS referenced_object ON referenced_object.object_id = fk.referenced_object_id
                JOIN sys.schemas AS referenced_schema ON referenced_schema.schema_id = referenced_object.schema_id
                LEFT JOIN sys.indexes AS referenced_index
                  ON referenced_index.object_id = fk.referenced_object_id AND referenced_index.index_id = fk.key_index_id
                WHERE fk.parent_object_id = OBJECT_ID(CASE WHEN @schema = N'' THEN QUOTENAME(@name)
                    ELSE QUOTENAME(@schema) + N'.' + QUOTENAME(@name) END)

                UNION ALL

                SELECT key_constraint.name,
                       CASE key_constraint.type WHEN 'PK' THEN N'Primary key' ELSE N'Unique' END,
                       column_info.name, CONVERT(int, index_column.key_ordinal),
                       CASE WHEN [index].is_disabled = 1 THEN N'Disabled' ELSE N'Enabled' END,
                       NULL, NULL
                FROM sys.key_constraints AS key_constraint
                JOIN sys.indexes AS [index]
                  ON [index].object_id = key_constraint.parent_object_id
                 AND [index].index_id = key_constraint.unique_index_id
                JOIN sys.index_columns AS index_column
                  ON index_column.object_id = [index].object_id AND index_column.index_id = [index].index_id
                JOIN sys.columns AS column_info
                  ON column_info.object_id = index_column.object_id AND column_info.column_id = index_column.column_id
                WHERE key_constraint.parent_object_id = OBJECT_ID(CASE WHEN @schema = N'' THEN QUOTENAME(@name)
                    ELSE QUOTENAME(@schema) + N'.' + QUOTENAME(@name) END) AND index_column.key_ordinal > 0

                UNION ALL

                SELECT check_constraint.name, N'Check', column_info.name, NULL,
                       CASE WHEN check_constraint.is_disabled = 1 THEN N'Disabled' ELSE N'Enabled' END,
                       NULL, NULL
                FROM sys.check_constraints AS check_constraint
                LEFT JOIN sys.columns AS column_info
                  ON column_info.object_id = check_constraint.parent_object_id
                 AND column_info.column_id = check_constraint.parent_column_id
                WHERE check_constraint.parent_object_id = OBJECT_ID(CASE WHEN @schema = N'' THEN QUOTENAME(@name)
                    ELSE QUOTENAME(@schema) + N'.' + QUOTENAME(@name) END)
            ) AS constraints
            ORDER BY constraint_name, position, column_name
            """, reader => new ConstraintInfo(reader.GetString(0), reader.GetString(1), reader.GetStringOrNull(2),
                reader.GetInt32OrNull(3), reader.GetString(4), reader.GetStringOrNull(5), reader.GetStringOrNull(6)),
            ("@schema", item.Schema), ("@name", item.Name));

    public Task<List<IndexInfo>> ReadIndexesAsync(string connectionString, DatabaseObject item) =>
        ReadAsync(connectionString,
            """
            SELECT [index].name, [index].type_desc,
                   CASE WHEN [index].is_unique = 1 THEN N'Unique' ELSE N'Nonunique' END,
                   column_info.name, CONVERT(int, index_column.key_ordinal),
                   CASE WHEN index_column.is_descending_key = 1 THEN N'DESC' ELSE N'ASC' END
            FROM sys.indexes AS [index]
            JOIN sys.index_columns AS index_column
              ON index_column.object_id = [index].object_id AND index_column.index_id = [index].index_id
            JOIN sys.columns AS column_info
              ON column_info.object_id = index_column.object_id AND column_info.column_id = index_column.column_id
            WHERE [index].object_id = OBJECT_ID(CASE WHEN @schema = N'' THEN QUOTENAME(@name)
                ELSE QUOTENAME(@schema) + N'.' + QUOTENAME(@name) END)
              AND [index].index_id > 0 AND [index].is_hypothetical = 0 AND index_column.key_ordinal > 0
            ORDER BY [index].index_id, index_column.key_ordinal
            """, reader => new IndexInfo(reader.GetString(0), reader.GetString(1), reader.GetString(2),
                reader.GetString(3), reader.GetInt32(4), reader.GetString(5)),
            ("@schema", item.Schema), ("@name", item.Name));

    private async Task<List<T>> ReadAsync<T>(string connectionString, string sql, Func<DbDataReader, T> readRow,
        params (string Name, string Value)[] parameters)
    {
        using var connection = createConnection(connectionString);
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            if (parameter is Microsoft.Data.SqlClient.SqlParameter sqlParameter)
            {
                sqlParameter.SqlDbType = SqlDbType.NVarChar;
            }
            else
            {
                parameter.DbType = DbType.String;
            }
            parameter.Size = 517;
            command.Parameters.Add(parameter);
        }

        using var reader = await command.ExecuteReaderAsync();
        return await QueryResultReader.ReadAllAsync(reader, readRow);
    }

}
