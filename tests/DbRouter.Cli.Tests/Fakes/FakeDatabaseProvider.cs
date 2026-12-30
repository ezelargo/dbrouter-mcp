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

    public Engine Engine => Engine.SqlServer;

    public ReadOnlyCheck CheckReadOnly(string sql) => ReadOnlyCheck.Ok;

    public Task<QueryResult> ExecuteAsync(
        RoutedConnection connection, string sql, QueryOptions options, CancellationToken cancellationToken)
    {
        Calls.Add((connection, sql));
        return Failure is null
            ? Task.FromResult(new QueryResult([new ResultSet(["answer"], [["42"]], false)], null))
            : Task.FromException<QueryResult>(Failure);
    }
}
