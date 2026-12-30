using System.Data;
using System.Data.Common;

namespace SqlWorkbench.DatabaseProviders.QueryExecution.Connections;

internal sealed class CommitOutcomeUnknownException(Exception cause)
    : InvalidOperationException("Commit outcome could not be confirmed. Verify the changes on the server before retrying.", cause);

internal static class QuerySessionConnection
{
    public static void EnsurePendingTransactionIsReachable(DbConnection connection, bool hasPendingChanges, bool commitOutcomeUnknown = false)
    {
        if (hasPendingChanges && (commitOutcomeUnknown || connection.State != ConnectionState.Open))
        {
            throw new InvalidOperationException(
                "The connection was lost with a pending transaction. Choose Rollback to clear the local transaction state before reconnecting.");
        }
    }

    public static bool CanFinishOnServer(DbConnection connection, bool commit, bool commitOutcomeUnknown = false)
    {
        EnsurePendingTransactionIsReachable(connection, hasPendingChanges: commit, commitOutcomeUnknown);
        return !commitOutcomeUnknown && connection.State == ConnectionState.Open;
    }

    public static async Task CommitAsync(DbConnection connection, DbTransaction transaction)
    {
        try
        {
            await transaction.CommitAsync();
        }
        catch (Exception error) when (error is DbException or InvalidOperationException)
        {
            try
            {
                await connection.CloseAsync();
            }
            catch (Exception closeError) when (closeError is DbException or InvalidOperationException)
            {
                throw new CommitOutcomeUnknownException(new AggregateException(error, closeError));
            }

            throw new CommitOutcomeUnknownException(error);
        }
    }

    public static async Task OpenAsync(DbConnection connection, bool hasPendingChanges, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsurePendingTransactionIsReachable(connection, hasPendingChanges);
        if (connection.State == ConnectionState.Open)
        {
            return;
        }
        if (connection.State == ConnectionState.Broken)
        {
            await connection.CloseAsync();
        }
        await connection.OpenAsync(cancellationToken);
    }
}
