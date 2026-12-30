using DbRouter.Core.Queries;
using DbRouter.Providers.SqlServer.Tests.Infrastructure;

namespace DbRouter.Providers.SqlServer.Tests.ReadOnly;

[Collection(SqlServerTests.Name)]
public class ReadOnlyIntegrationTests(SqlServerFixture server) : IAsyncLifetime
{
    private readonly SqlServerProvider _provider = new();
    private TestDatabase _database = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _database = await server.CreateDatabaseAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task No_refused_request_changes_the_database()
    {
        var before = await _database.SnapshotAsync();
        foreach (string sql in ReadOnlyCases.Refused.Select(row => row.Data))
        {
            var error = await Assert.ThrowsAsync<QueryException>(() => ExecuteAsync(sql));
            Assert.Equal(QueryErrorKind.ReadOnlyRefused, error.Kind);
            Assert.StartsWith("Connection 'clientA_dev' is read-only. Refused: ", error.Message, StringComparison.Ordinal);
        }

        Assert.Equal(before, await _database.SnapshotAsync());
    }

    [Fact]
    public async Task Every_accepted_request_runs()
    {
        var before = await _database.SnapshotAsync();
        foreach (string sql in ReadOnlyCases.Accepted.Select(row => row.Data))
        {
            await ExecuteAsync(sql);
        }

        Assert.Equal(before, await _database.SnapshotAsync());
    }

    [Theory]
    [InlineData("DELETE FROM dbo.qs_scratch")]
    [InlineData("EXEC dbo.qs_write")]
    [InlineData("DROP TABLE dbo.qs_scratch")]
    [InlineData("CREATE TABLE dbo.t (id int)")]
    [InlineData("GRANT SELECT ON dbo.qs_scratch TO public")]
    [InlineData("TRUNCATE TABLE dbo.qs_scratch")]
    [InlineData("UPDATE dbo.qs_scratch SET name = 'x'; SELECT 1 / 0")]
    public async Task Without_the_first_check_the_rollback_still_undoes_the_change(string sql)
    {
        var before = await _database.SnapshotAsync();
        try
        {
            await SqlServerProvider.RunAsync(_database.Connection(readOnly: true), sql, new QueryOptions(), onlyReads: false, rollBack: true, [], Token);
        }
        catch (QueryException error) when (error.Message.Contains("8134", StringComparison.Ordinal))
        {
            // The division by zero: the update before it must be undone too.
        }

        Assert.Equal(before, await _database.SnapshotAsync());
    }

    [Fact]
    public async Task Cancelling_undoes_the_change_too()
    {
        var before = await _database.SnapshotAsync();
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        source.CancelAfter(TimeSpan.FromMilliseconds(500));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SqlServerProvider.RunAsync(
            _database.Connection(readOnly: true),
            "DELETE FROM dbo.qs_scratch; WAITFOR DELAY '00:00:20'",
            new QueryOptions(),
            onlyReads: false,
            rollBack: true,
            [],
            source.Token));
        Assert.Equal(before, await _database.SnapshotAsync());
    }

    private Task<QueryResult> ExecuteAsync(string sql) =>
        _provider.ExecuteAsync(_database.Connection(readOnly: true), sql, new QueryOptions(), Token);
}
