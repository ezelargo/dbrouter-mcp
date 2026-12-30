using DbRouter.Providers.SqlServer;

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
}
