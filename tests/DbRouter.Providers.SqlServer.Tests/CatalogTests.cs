using DbRouter.Core.Queries;
using DbRouter.Providers.SqlServer.Tests.Infrastructure;

namespace DbRouter.Providers.SqlServer.Tests;

[Collection(SqlServerTests.Name)]
public class CatalogTests(SqlServerFixture server) : IAsyncLifetime
{
    private readonly SqlServerProvider _provider = new();
    private TestDatabase _database = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await server.CreateDatabaseAsync();
        await _database.RunAsync("CREATE SCHEMA sales");
        await _database.RunAsync("CREATE TABLE sales.orders (id int)");
        await _database.RunAsync("CREATE VIEW sales.a_view AS SELECT 1 AS a");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<ResultSet> TablesAsync(string? schema, bool readOnly = true) =>
        Assert.Single((await _provider.ListTablesAsync(_database.Connection(readOnly), schema, new QueryOptions(), Token)).ResultSets);

    [Fact]
    public async Task Schemas_have_their_owner()
    {
        var result = await _provider.ListSchemasAsync(_database.Connection(readOnly: true), new QueryOptions(), Token);
        var set = Assert.Single(result.ResultSets);
        Assert.Equal(
            ["SCHEMA_NAME", "SCHEMA_OWNER", "DEFAULT_CHARACTER_SET_CATALOG", "DEFAULT_CHARACTER_SET_SCHEMA", "DEFAULT_CHARACTER_SET_NAME"],
            set.Columns);
        Assert.Contains(set.Rows, row => row[0] == "sales" && row[1] == "dbo");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Tables_have_their_row_count_and_views_are_left_out(bool readOnly)
    {
        var set = await TablesAsync(null, readOnly);
        Assert.Equal(["TABLE_SCHEMA", "TABLE_NAME", "TABLE_TYPE", "ROW_COUNT"], set.Columns);
        Assert.Equal([["dbo", "qs_scratch", "BASE TABLE", "3"], ["sales", "orders", "BASE TABLE", "0"]], set.Rows);
    }

    [Theory]
    [InlineData("sales", 1)]
    [InlineData("missing", 0)]
    [InlineData("' OR 1=1 --", 0)]
    [InlineData("sales'; DROP TABLE sales.orders; --", 0)]
    public async Task Schema_filter_is_data_and_never_sql(string schema, int count)
    {
        Assert.Equal(count, (await TablesAsync(schema)).Rows.Count);
        Assert.Equal(2, (await TablesAsync(null)).Rows.Count);
    }
}
