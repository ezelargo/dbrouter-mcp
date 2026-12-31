using DbRouter.Cli.Mcp;
using DbRouter.Core.Names;
using DbRouter.Core.Providers;
using DbRouter.Core.Queries;
using DbRouter.Core.Routing;
using DbRouter.Providers.SqlServer;
using DbRouter.TestSupport;
using ModelContextProtocol.Protocol;

namespace DbRouter.Cli.Tests;

/// <summary>
/// Calls every tool with the real provider and recognizable secrets. A login refused by a real
/// server is covered with the provider's tests.
/// </summary>
public class SecretLeakToolTests
{
    public static TheoryData<string> Connections => ["unreachable", "bad_host", "bad_value", "not_json", "missing", "Password=sentinelPass"];

    [Theory]
    [MemberData(nameof(Connections))]
    public async Task No_tool_result_or_log_line_holds_a_secret(string connection)
    {
        var store = new InMemoryConnectionStore();
        const string secret = "User Id=sentinelUser;Password=sentinelPass;Application Name=sentinelApp;Connect Timeout=1";
        Add("unreachable", $"Server=127.0.0.1,1;Database=sentinelDb;{secret}");
        Add("bad_host", $"Server=sentinel-host.invalid;{secret}");
        Add("bad_value", $"Server=x;Encrypt=sentinel;{secret}");
        store.AddRaw("DBRouter:companyA:not_json", "{ sentinelPass");
        void Add(string name, string value) => store.AddRaw(
            $"DBRouter:companyA:{name}",
            $$"""{"formatVersion":1,"engine":"sqlserver","environment":"dev","readOnly":false,"connectionString":"{{value}}"}""");

        var log = new StringWriter();
        var options = new QueryOptions();
        using var pipeline = new ToolCallPipeline(options, log, TimeProvider.System);
        var tools = new DbRouterTools(
            new ConnectionCatalog(store, [new SqlServerConnectionStringValidator()], Name.Create("companyA"), null, false),
            new ProviderRegistry([new SqlServerProvider()]),
            pipeline,
            options,
            new CallNotice { Sql = ShowSql.Full });
        var token = TestContext.Current.CancellationToken;

        var results = await Task.WhenAll(
            tools.ListConnections(null, token),
            tools.ListConnections(connection, token),
            tools.ExecuteSql(connection, "SELECT 1", cancellationToken: token),
            tools.ListSchemas(connection, cancellationToken: token),
            tools.ListTables(connection, null, cancellationToken: token));

        Assert.All(results.Skip(2), r => Assert.True(r.IsError));
        var text = string.Join('\n', results.SelectMany(r => r.Content).Cast<TextContentBlock>().Select(c => c.Text)) + log;
        Assert.DoesNotContain("sentinel", text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(5, log.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
    }
}
