using System.Data;
using DbRouter.Core.Connections;
using DbRouter.Core.Providers;
using DbRouter.Core.Queries;
using DbRouter.Core.Routing;
using DbRouter.Providers.SqlServer.ReadOnly;
using Microsoft.Data.SqlClient;

namespace DbRouter.Providers.SqlServer;

/// <summary>Runs queries on SQL Server.</summary>
public sealed class SqlServerProvider : IDatabaseProvider
{
    /// <summary>Longest application name SQL Server accepts.</summary>
    private const int MaxApplicationName = 128;

    public Engine Engine => Engine.SqlServer;

    public ReadOnlyCheck CheckReadOnly(string sql) => ReadOnlyClassifier.Check(sql);

    public async Task<QueryResult> ExecuteAsync(
        RoutedConnection connection, string sql, QueryOptions options, CancellationToken cancellationToken)
    {
        var check = CheckReadOnly(sql);
        if (connection.ReadOnly && !check.Allowed)
        {
            throw new QueryException(
                QueryErrorKind.ReadOnlyRefused,
                $"Connection '{connection.Name}' is read-only. Refused: {check.Reason}");
        }

        return await RunAsync(connection, sql, options, check.Allowed, connection.ReadOnly, [], cancellationToken);
    }

    public Task<QueryResult> ListSchemasAsync(
        RoutedConnection connection, QueryOptions options, CancellationToken cancellationToken) =>
        RunCatalogAsync(connection, CatalogQueries.Schemas, options, [], cancellationToken);

    public Task<QueryResult> ListTablesAsync(
        RoutedConnection connection, string? schema, QueryOptions options, CancellationToken cancellationToken) =>
        RunCatalogAsync(
            connection,
            CatalogQueries.Tables,
            options,
            [new SqlParameter(CatalogQueries.SchemaParameter, SqlDbType.NVarChar, 128) { Value = (object?)schema ?? DBNull.Value }],
            cancellationToken);

    /// <summary>Both read-only layers, also on a writable connection.</summary>
    private async Task<QueryResult> RunCatalogAsync(
        RoutedConnection connection,
        string sql,
        QueryOptions options,
        IReadOnlyList<SqlParameter> parameters,
        CancellationToken cancellationToken)
    {
        var check = CheckReadOnly(sql);
        return check.Allowed
            ? await RunAsync(connection, sql, options, onlyReads: true, rollBack: true, parameters, cancellationToken)
            : throw new QueryException(QueryErrorKind.Internal, "The catalog query is not read-only.");
    }

    /// <summary>
    /// Runs the request without the first check. Only tests call it directly, to prove that the
    /// rollback works on its own.
    /// </summary>
    /// <param name="onlyReads">
    /// Whether the request can be cancelled at the row limit. Cancelling one that changes data
    /// would undo or skip those changes, so its remaining rows are read and dropped instead.
    /// </param>
    /// <param name="rollBack">Whether to undo whatever the request changed.</param>
    internal static async Task<QueryResult> RunAsync(
        RoutedConnection connection,
        string sql,
        QueryOptions options,
        bool onlyReads,
        bool rollBack,
        IReadOnlyList<SqlParameter> parameters,
        CancellationToken cancellationToken)
    {
        var connecting = true;
        try
        {
            await using var database = new SqlConnection(BuildConnectionString(connection));
            await database.OpenAsync(cancellationToken);
            connecting = false;

            // Never committed: disposing it, also after an error or a cancellation, rolls it back.
            await using var transaction = rollBack
                ? (SqlTransaction)await database.BeginTransactionAsync(cancellationToken)
                : null;
            await using var command = new SqlCommand(sql, database, transaction)
            {
                CommandTimeout = options.TimeoutSeconds,
            };
            command.Parameters.AddRange([.. parameters]);
            return await ReadAsync(command, options, onlyReads, cancellationToken);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            // The driver reports a cancellation in several ways.
            throw connecting
                ? new OperationCanceledException(cancellationToken)
                : new QueryStoppedException(cancellationToken);
        }
        catch (SqlException error)
        {
            throw SqlErrorMapper.Map(error, connection, connecting);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // Only the type: the message of an unknown error could hold connection details.
            throw new QueryException(
                connecting ? QueryErrorKind.Unreachable : QueryErrorKind.Internal,
                $"{(connecting ? "Could not connect with" : "The request failed on")} connection '{connection.Name}' ({error.GetType().Name}).");
        }
    }

    internal static string BuildConnectionString(RoutedConnection connection)
    {
        var name = $"DB Router - {connection.Profile}/{connection.Name}";
        return new SqlConnectionStringBuilder(connection.ConnectionString)
        {
            ApplicationName = name.Length > MaxApplicationName ? name[..MaxApplicationName] : name,
            PersistSecurityInfo = false,
        }.ConnectionString;
    }

    private static async Task<QueryResult> ReadAsync(
        SqlCommand command, QueryOptions options, bool onlyReads, CancellationToken cancellationToken)
    {
        var sets = new List<ResultSet>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        do
        {
            if (reader.FieldCount == 0)
            {
                continue;
            }

            var columns = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToArray();
            var rows = new List<string[]>();
            var truncated = false;
            while (await reader.ReadAsync(cancellationToken))
            {
                if (rows.Count < options.MaxRows)
                {
                    rows.Add(ReadRow(reader, options));
                    continue;
                }

                truncated = true;
                if (onlyReads)
                {
                    command.Cancel();
                    sets.Add(new ResultSet(columns, rows, truncated));
                    return new QueryResult(sets, null, Stopped: true);
                }
            }

            sets.Add(new ResultSet(columns, rows, truncated));
        }
        while (await reader.NextResultAsync(cancellationToken));

        await reader.CloseAsync();
        return new QueryResult(sets, reader.RecordsAffected < 0 ? null : reader.RecordsAffected);
    }

    private static string[] ReadRow(SqlDataReader reader, QueryOptions options)
    {
        var row = new string[reader.FieldCount];
        for (var i = 0; i < row.Length; i++)
        {
            row[i] = CellFormatter.Format(reader.GetValue(i), options);
        }

        return row;
    }
}
