using DbRouter.Cli.Mcp;
using DbRouter.Core.Names;
using DbRouter.Core.Providers;
using DbRouter.Core.Queries;
using DbRouter.Core.Routing;
using DbRouter.Core.Stores;
using DbRouter.Providers.SqlServer;
using DbRouter.TestSupport;
using ModelContextProtocol.Protocol;

namespace DbRouter.Cli.Tests;

/// <summary>The tools of one server instance over an in-memory store.</summary>
internal sealed class ToolHarness
{
    private readonly StringWriter _log = new() { NewLine = "\n" };

    public ToolHarness(
        IDatabaseProvider provider,
        string? environment = null,
        bool readOnly = false,
        IConnectionSource? source = null,
        CallNotice? notice = null)
    {
        var options = new QueryOptions();
        Tools = new DbRouterTools(
            new ConnectionCatalog(
                source ?? Store,
                [new SqlServerConnectionStringValidator()],
                Name.Create("companyA"),
                environment is null ? null : Name.Create(environment),
                readOnly),
            new ProviderRegistry([provider]),
            new ToolCallPipeline(options, _log, TimeProvider.System),
            options,
            notice ?? new CallNotice());
    }

    public InMemoryConnectionStore Store { get; } = new();

    public DbRouterTools Tools { get; }

    public string Log => _log.ToString();

    public void Given(string name, string environment = "dev", string? tenant = null, bool readOnly = true) =>
        Store.AddRaw(
            $"DBRouter:companyA:{name}",
            $$"""{"formatVersion":1,"engine":"sqlserver",{{(tenant is null ? "" : $"\"tenant\":\"{tenant}\",")}}"environment":"{{environment}}","readOnly":{{(readOnly ? "true" : "false")}},"connectionString":"{{CliHarness.Secret}}"}""");

    public Task<string> ListAsync(string? tenant = null, bool fails = false) =>
        TextAsync(Tools.ListConnections(tenant, TestContext.Current.CancellationToken), fails);

    public Task<string> ExecuteAsync(string connection, string sql, bool fails = false) =>
        TextAsync(Tools.ExecuteSql(connection, sql, cancellationToken: TestContext.Current.CancellationToken), fails);

    public Task<string> SchemasAsync(string connection, bool fails = false) =>
        TextAsync(Tools.ListSchemas(connection, cancellationToken: TestContext.Current.CancellationToken), fails);

    public Task<string> TablesAsync(string connection, string? schema = null, bool fails = false) =>
        TextAsync(Tools.ListTables(connection, schema, cancellationToken: TestContext.Current.CancellationToken), fails);

    private async Task<string> TextAsync(Task<CallToolResult> call, bool fails)
    {
        var result = await call;
        var text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        Assert.True(fails == (result.IsError ?? false), text);
        Assert.DoesNotContain("sentinel", text + Log, StringComparison.Ordinal);
        return text;
    }
}
