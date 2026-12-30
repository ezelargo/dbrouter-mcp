using DbRouter.Core.Connections;
using DbRouter.Core.Providers;
using DbRouter.Core.Queries;
using DbRouter.Core.Routing;

namespace DbRouter.Cli.Tests.Fakes;

/// <summary>Records what it is asked to run and answers one row.</summary>
internal sealed class FakeDatabaseProvider : IDatabaseProvider
{
    public List<(RoutedConnection Connection, string Sql)> Calls { get; } = [];

    public Exception? Failure { get; set; }

    /// <summary>Like <see cref="Failure"/>, but depends on the connection.</summary>
    public Func<RoutedConnection, Exception?>? FailureFor { get; set; }

    public Engine Engine => Engine.SqlServer;

    public ReadOnlyCheck CheckReadOnly(string sql) => ReadOnlyCheck.Ok;

    public Task<QueryResult> ExecuteAsync(
        RoutedConnection connection, string sql, QueryOptions options, CancellationToken cancellationToken) =>
        AnswerAsync(connection, sql);

    public Task<QueryResult> ListSchemasAsync(
        RoutedConnection connection, QueryOptions options, CancellationToken cancellationToken) =>
        AnswerAsync(connection, "schemas");

    public Task<QueryResult> ListTablesAsync(
        RoutedConnection connection, string? schema, QueryOptions options, CancellationToken cancellationToken) =>
        schema == "empty"
            ? Task.FromResult(new QueryResult([new ResultSet(["TABLE_NAME"], [], false)], null))
            : AnswerAsync(connection, $"tables of {schema ?? "every schema"}");

    private Task<QueryResult> AnswerAsync(RoutedConnection connection, string sql)
    {
        Calls.Add((connection, sql));
        var failure = Failure ?? FailureFor?.Invoke(connection);
        return failure is null
            ? Task.FromResult(new QueryResult([new ResultSet(["answer"], [["42"]], false)], null))
            : Task.FromException<QueryResult>(failure);
    }
}
