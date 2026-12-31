using System.Diagnostics;
using DbRouter.Cli.Mcp;
using DbRouter.Core.Names;
using DbRouter.Core.Providers;
using DbRouter.Core.Queries;
using DbRouter.Core.Routing;
using DbRouter.Providers.SqlServer.Tests.Infrastructure;
using DbRouter.TestSupport;

namespace DbRouter.Providers.SqlServer.Tests;

/// <summary>One process must serve many databases at once as fast as one process for each.</summary>
[Collection(SqlServerTests.Name)]
public class LoadTests(SqlServerFixture server, ITestOutputHelper output)
{
    private const int Databases = 24;

    // Half a second of waiting on the server and then 500 rows: what is measured is the router and
    // not how many processors the test server has.
    private const string Sql =
        "WAITFOR DELAY '00:00:00.500'; SELECT TOP 500 name, object_id, create_date FROM sys.all_objects ORDER BY object_id";

    [Fact]
    public async Task Twenty_four_databases_at_once_take_as_long_as_one()
    {
        var token = TestContext.Current.CancellationToken;
        var store = new InMemoryConnectionStore();
        for (var i = 0; i < Databases; i++)
        {
            var database = await server.CreateDatabaseAsync();
            store.AddRaw(
                $"DBRouter:companyA:c{i}",
                $$"""{"formatVersion":1,"engine":"sqlserver","environment":"dev","readOnly":false,"connectionString":"{{database.ConnectionString}}"}""");
        }

        var options = new QueryOptions(); // the defaults must be enough
        using var pipeline = new ToolCallPipeline(options, TextWriter.Null, TimeProvider.System);
        var tools = new DbRouterTools(
            new ConnectionCatalog(store, [new SqlServerConnectionStringValidator()], Name.Create("companyA"), null, false),
            new ProviderRegistry([new SqlServerProvider()]),
            pipeline,
            options,
            new CallNotice());

        async Task<double> MeasureAsync(int i)
        {
            var started = Stopwatch.GetTimestamp();
            var result = await tools.ExecuteSql($"c{i}", Sql, cancellationToken: token);
            var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            Assert.False(result.IsError);
            return elapsed;
        }

        // The first round opens the connections, which are then reused.
        var first = await Task.WhenAll(Enumerable.Range(0, Databases).Select(MeasureAsync));

        var alone = new List<double>();
        for (var i = 0; i < 5; i++)
        {
            alone.Add(await MeasureAsync(i));
        }

        var together = await Task.WhenAll(Enumerable.Range(0, Databases).Select(MeasureAsync));

        var solo = alone.Order().ElementAt(alone.Count / 2);
        output.WriteLine($"alone {solo:F0} ms; together from {together.Min():F0} to {together.Max():F0} ms; first round up to {first.Max():F0} ms");
        Assert.InRange(together.Max(), 0, (solo * 1.10) + 50);
    }
}
