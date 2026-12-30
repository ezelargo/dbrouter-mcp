using DbRouter.Cli.Tests.Fakes;

namespace DbRouter.Cli.Tests;

public class DbRouterToolsTests
{
    private readonly FakeDatabaseProvider _provider = new();
    private readonly ToolHarness _server;

    public DbRouterToolsTests() => _server = new ToolHarness(_provider);

    private void GivenConnections()
    {
        _server.Given("clientA_prod", "prod", "clientA");
        _server.Given("clientA_dev", "dev", "clientA", readOnly: false);
        _server.Given("central", "prod");
        _server.Store.AddRaw("DBRouter:companyA:clientA_old", "sentinel");
    }

    [Fact]
    public async Task List_shows_everything_the_agent_needs_and_no_secret()
    {
        GivenConnections();
        Assert.Equal(
            """
            NAME          TENANT   ENGINE     ENV   ACCESS      AVAILABLE
            central       -        sqlserver  prod  read-only   yes
            clientA_dev   clientA  sqlserver  dev   read-write  yes
            clientA_old   -        -          -     -           no: not a valid definition
            clientA_prod  clientA  sqlserver  prod  read-only   yes
            """.ReplaceLineEndings("\n"),
            await _server.ListAsync());
        Assert.Empty(_provider.Calls);
    }

    [Fact]
    public async Task List_can_show_one_tenant()
    {
        GivenConnections();
        var text = await _server.ListAsync(" CLIENTa ");
        Assert.Contains("clientA_dev", text, StringComparison.Ordinal);
        Assert.DoesNotContain("central", text, StringComparison.Ordinal);

        Assert.Equal(
            "No connections for that tenant. Existing tenants: clientA", await _server.ListAsync("sentinel=1"));
        Assert.Contains("central", await _server.ListAsync(""), StringComparison.Ordinal);
    }

    [Fact]
    public async Task List_of_an_empty_profile_says_how_to_add_a_connection() =>
        Assert.StartsWith("No connections in profile 'companyA'. Add one with:", await _server.ListAsync(), StringComparison.Ordinal);

    [Fact]
    public async Task Execute_runs_on_the_named_connection_only()
    {
        GivenConnections();
        Assert.Contains("42", await _server.ExecuteAsync("CLIENTA_dev", "SELECT 42 AS answer"), StringComparison.Ordinal);
        var (connection, sql) = Assert.Single(_provider.Calls);
        Assert.Equal(("companyA/clientA_dev", false, "SELECT 42 AS answer"), (connection.ToString(), connection.ReadOnly, sql));
        Assert.Contains("execute_sql connection=CLIENTA_dev ", _server.Log, StringComparison.Ordinal);
        Assert.Contains("rows=1 outcome=ok\n", _server.Log, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("missing", "SELECT 1", "Connection 'missing' does not exist here. Valid names: central, clientA_dev, clientA_prod")]
    [InlineData("Password=sentinel", "SELECT 1", "That is not a connection name.")]
    [InlineData("clientA_old", "SELECT 1", "Connection 'clientA_old' is not available: not a valid definition")]
    [InlineData("clientA_dev", "", "The SQL is empty.")]
    [InlineData("clientA_dev", " \n\t", "The SQL is empty.")]
    public async Task Execute_explains_what_is_wrong_without_running_anything(string connection, string sql, string message)
    {
        GivenConnections();
        Assert.StartsWith(message, await _server.ExecuteAsync(connection, sql, fails: true), StringComparison.Ordinal);
        Assert.Empty(_provider.Calls);
    }

    [Fact]
    public async Task Schemas_and_tables_come_from_the_named_connection()
    {
        GivenConnections();
        await _server.SchemasAsync("central");
        await _server.TablesAsync("central");
        await _server.TablesAsync("central", " sales ");
        Assert.Equal(["schemas", "tables of every schema", "tables of sales"], _provider.Calls.Select(c => c.Sql));
        Assert.All(_provider.Calls, c => Assert.Equal("central", c.Connection.Name.Value));

        Assert.Equal("No tables found in schema 'empty'.", await _server.TablesAsync("central", "empty"));
        Assert.Contains("Valid names:", await _server.SchemasAsync("missing", fails: true), StringComparison.Ordinal);
        Assert.Contains("Valid names:", await _server.TablesAsync("missing", fails: true), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unexpected_errors_show_only_their_type()
    {
        GivenConnections();
        _provider.Failure = new InvalidOperationException(CliHarness.Secret);
        Assert.Equal("Internal error (InvalidOperationException).", await _server.ExecuteAsync("central", "SELECT 1", fails: true));
    }
}
