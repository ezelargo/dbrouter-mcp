using DbRouter.Cli.Mcp;
using DbRouter.Providers.SqlServer;
using ModelContextProtocol.Server;

namespace DbRouter.Cli.Tests;

/// <summary>With the real provider: a refused request never gets as far as connecting.</summary>
public class ReadOnlyToolTests
{
    [Theory]
    [InlineData(false, true, "DELETE FROM t", "DELETE statement.")]
    [InlineData(true, true, "EXEC dbo.do_it", "EXECUTE of procedure 'do_it'.")]
    [InlineData(true, false, "DROP TABLE t", "DROP TABLE statement.")]
    public async Task Changes_are_refused(bool readOnlyInstance, bool storedReadOnly, string sql, string kind)
    {
        var server = new ToolHarness(new SqlServerProvider(), readOnly: readOnlyInstance);
        server.Given("clientA_prod", "prod", readOnly: storedReadOnly);

        Assert.Equal(
            $"Connection 'clientA_prod' is read-only. Refused: {kind}",
            await server.ExecuteAsync("clientA_prod", sql, fails: true));
        Assert.Contains("outcome=ReadOnlyRefused", server.Log, StringComparison.Ordinal);
        Assert.Contains("read-only", await server.ListAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public void Read_only_instance_tells_the_agent_that_no_tool_changes_data()
    {
        var tools = new ToolHarness(new SqlServerProvider()).Tools;
        var execute = McpServerTool.Create(tools.ExecuteSql);
        Assert.NotEqual(true, execute.ProtocolTool.Annotations?.ReadOnlyHint);

        McpServerHost.DeclareReadOnly(new McpServerOptions { ToolCollection = [execute] });
        Assert.Equal((true, false), (execute.ProtocolTool.Annotations?.ReadOnlyHint, execute.ProtocolTool.Annotations?.DestructiveHint));
    }
}
