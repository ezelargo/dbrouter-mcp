using System.Diagnostics;
using DbRouter.Core.Queries;
using DbRouter.Providers.SqlServer.Tests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace DbRouter.Providers.SqlServer.Tests;

[Collection(SqlServerTests.Name)]
public class SqlServerProviderTests(SqlServerFixture server) : IAsyncLifetime
{
    private const string ManyRows =
        "SELECT a.object_id AS id FROM sys.all_objects a CROSS JOIN sys.all_objects b CROSS JOIN sys.all_objects c";

    private readonly SqlServerProvider _provider = new();
    private TestDatabase _database = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _database = await server.CreateDatabaseAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Task<QueryResult> ExecuteAsync(string sql, bool readOnly = false, QueryOptions? options = null) =>
        _provider.ExecuteAsync(_database.Connection(readOnly), sql, options ?? new QueryOptions(), Token);

    private async Task<QueryException> FailsAsync(string sql, bool readOnly = false, QueryOptions? options = null) =>
        await Assert.ThrowsAsync<QueryException>(() => ExecuteAsync(sql, readOnly, options));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Select_returns_rows(bool readOnly)
    {
        var result = await ExecuteAsync("SELECT id, name FROM dbo.qs_scratch ORDER BY id", readOnly);
        var set = Assert.Single(result.ResultSets);
        Assert.Equal(["id", "name"], set.Columns);
        Assert.Equal([["1", "one"], ["2", "two"], ["3", "NULL"]], set.Rows);
        Assert.Equal((null, 3), (result.RowsAffected, result.RowCount));
    }

    [Fact]
    public async Task Every_result_set_is_returned()
    {
        var result = await ExecuteAsync("SELECT 1 AS a; SELECT 2 AS b WHERE 1 = 0; EXEC sp_pkeys 'qs_scratch'", readOnly: true);
        Assert.Equal(3, result.ResultSets.Count);
        Assert.Empty(result.ResultSets[1].Rows);
        Assert.Contains("qs_scratch", result.ResultSets[2].Rows.Single());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Row_limit_stops_a_huge_query_at_once(bool readOnly)
    {
        var watch = Stopwatch.StartNew();
        var result = await ExecuteAsync(ManyRows, readOnly, new QueryOptions { MaxRows = 5 });
        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(10));
        Assert.Equal((5, true), (result.ResultSets.Single().Rows.Count, result.ResultSets.Single().Truncated));

        // The connection goes back to the pool in good shape.
        Assert.Equal("1", (await ExecuteAsync("SELECT 1 AS a", readOnly)).ResultSets.Single().Rows.Single().Single());
    }

    [Fact]
    public async Task Exactly_the_limit_is_not_reported_as_cut() =>
        Assert.False((await ExecuteAsync("SELECT id FROM dbo.qs_scratch", options: new QueryOptions { MaxRows = 3 })).ResultSets.Single().Truncated);

    [Fact]
    public async Task Row_limit_does_not_undo_a_change()
    {
        var result = await ExecuteAsync(
            "UPDATE dbo.qs_scratch SET name = 'x' OUTPUT inserted.id; UPDATE dbo.qs_scratch SET name = name + 'y'",
            options: new QueryOptions { MaxRows = 1 });
        Assert.True(result.ResultSets.Single().Truncated);
        Assert.Equal("3", await _database.ScalarAsync("SELECT COUNT(*) FROM dbo.qs_scratch WHERE name = 'xy'"));
    }

    [Fact]
    public async Task Writable_connection_reports_rows_affected()
    {
        Assert.Equal(2, (await ExecuteAsync("UPDATE dbo.qs_scratch SET name = 'x' WHERE id < 3")).RowsAffected);
        Assert.Null((await ExecuteAsync("CREATE TABLE dbo.other (id int)")).RowsAffected);
        Assert.Equal("2", await _database.ScalarAsync("SELECT COUNT(*) FROM dbo.qs_scratch WHERE name = 'x'"));
    }

    [Fact]
    public async Task Timeout_cancels_the_request()
    {
        var watch = Stopwatch.StartNew();
        var error = await FailsAsync("WAITFOR DELAY '00:00:20'", options: new QueryOptions { TimeoutSeconds = 1 });
        Assert.Equal(QueryErrorKind.Timeout, error.Kind);
        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Cancelling_ends_the_request()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        source.CancelAfter(TimeSpan.FromMilliseconds(500));
        var watch = Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _provider.ExecuteAsync(
            _database.Connection(readOnly: false), "WAITFOR DELAY '00:00:20'", new QueryOptions(), source.Token));
        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Database_errors_keep_the_server_message()
    {
        var error = await FailsAsync("SELECT * FROM dbo.missing", readOnly: true);
        Assert.Equal(QueryErrorKind.DatabaseError, error.Kind);
        Assert.Contains("208", error.Message, StringComparison.Ordinal);
        Assert.Contains("dbo.missing", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Password", "sentinel-wrong", QueryErrorKind.LoginFailed)]
    [InlineData("Initial Catalog", "missing_db", QueryErrorKind.LoginFailed)]
    [InlineData("Data Source", "127.0.0.1,1", QueryErrorKind.Unreachable)]
    [InlineData("Trust Server Certificate", "false", QueryErrorKind.Unreachable)]
    public async Task Connection_failures_say_what_happened_and_nothing_else(string key, string value, QueryErrorKind kind)
    {
        var builder = new SqlConnectionStringBuilder(_database.ConnectionString) { ConnectTimeout = 5, Encrypt = true, [key] = value };
        var error = await Assert.ThrowsAsync<QueryException>(() => _provider.ExecuteAsync(
            _database.Connection(readOnly: true, builder.ConnectionString), "SELECT 1", new QueryOptions(), Token));
        Assert.Equal(kind, error.Kind);
        Assert.DoesNotContain(builder.Password, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(builder.DataSource, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Each_connection_identifies_itself()
    {
        var own = new SqlConnectionStringBuilder(_database.ConnectionString) { ApplicationName = "something else" };
        var result = await _provider.ExecuteAsync(
            _database.Connection(readOnly: true, own.ConnectionString),
            "SELECT program_name FROM sys.dm_exec_sessions WHERE session_id = @@SPID",
            new QueryOptions(),
            Token);
        Assert.Equal("DB Router - companyA/clientA_dev", result.ResultSets.Single().Rows.Single().Single());
    }

    [Fact]
    public async Task Refusing_opens_no_connection()
    {
        const string sessions = "SELECT COUNT(*) FROM sys.dm_exec_sessions WHERE database_id = DB_ID() AND program_name LIKE 'DB Router - %'";
        await FailsAsync("DELETE FROM dbo.qs_scratch", readOnly: true);
        Assert.Equal("0", await _database.ScalarAsync(sessions));

        await ExecuteAsync("SELECT 1 AS a", readOnly: true);
        Assert.Equal("1", await _database.ScalarAsync(sessions));
    }
}
