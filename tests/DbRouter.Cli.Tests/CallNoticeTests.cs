using DbRouter.Cli.Mcp;
using ModelContextProtocol;

namespace DbRouter.Cli.Tests;

public class CallNoticeTests
{
    private sealed class Progress : IProgress<ProgressNotificationValue>
    {
        public List<ProgressNotificationValue> Sent { get; } = [];

        public void Report(ProgressNotificationValue value) => Sent.Add(value);
    }

    private static string? Text(ShowSql show, string? sql, int chars = 80) =>
        new CallNotice { Sql = show, Chars = chars }.Text("a_dev", sql);

    [Theory]
    [InlineData(ShowSql.None, 80, "▶ a_dev")]
    [InlineData(ShowSql.Short, 80, "▶ a_dev · SELECT a, 'ñ' FROM t")]
    [InlineData(ShowSql.Short, 10, "▶ a_dev · SELECT a,…")]
    [InlineData(ShowSql.Full, 10, "▶ a_dev\nSELECT a,\n\t'ñ'\nFROM t")]
    public void Shows_as_much_of_the_query_as_asked(ShowSql show, int chars, string text) =>
        Assert.Equal(text, Text(show, "\r\nSELECT a,\r\n\t'ñ'\nFROM t\n", chars));

    [Fact]
    public void Cuts_long_queries()
    {
        Assert.Equal("▶ a_dev · " + new string('x', 80) + "…", Text(ShowSql.Short, new string('x', 81)));
        Assert.Equal("▶ a_dev\n" + new string('x', 5_000) + "…", Text(ShowSql.Full, new string('x', 20_000)));
        Assert.Equal("▶ a_dev · 123456789…", Text(ShowSql.Short, "123456789😀0", 10));
    }

    [Fact]
    public void Removes_what_a_terminal_could_obey()
    {
        Assert.Equal("▶ a_dev · [31mSELECT 1", Text(ShowSql.Short, "\u001b[31mSELECT\a 1\u009b"));
        Assert.Equal("▶ a_dev\n[31mSELECT 1", Text(ShowSql.Full, "\u001b[31mSELECT\a 1\u009b"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" \n")]
    public void Without_a_query_shows_the_connection(string? sql)
    {
        Assert.Equal("▶ a_dev", Text(ShowSql.Short, sql));
        Assert.Equal("▶ a_dev", Text(ShowSql.Full, sql));
    }

    [Fact]
    public async Task Every_tool_with_a_connection_announces_it_once()
    {
        var progress = new Progress();
        var server = new ToolHarness(new Fakes.FakeDatabaseProvider(), notice: new CallNotice { Sql = ShowSql.Short });
        server.Given("a_dev");
        var token = TestContext.Current.CancellationToken;
        await server.Tools.ExecuteSql("a_dev", "SELECT 1", progress, token);
        await server.Tools.ListSchemas("a_dev", progress, token);
        await server.Tools.ListTables("a_dev", null, progress, token);
        Assert.Equal(["▶ a_dev · SELECT 1", "▶ a_dev", "▶ a_dev"], progress.Sent.Select(p => p.Message));
        Assert.All(progress.Sent, p => Assert.Null(p.Total));
    }

    [Fact]
    public async Task Something_that_is_not_a_name_is_never_shown()
    {
        var progress = new Progress();
        var server = new ToolHarness(new Fakes.FakeDatabaseProvider(), notice: new CallNotice { Sql = ShowSql.Full });
        await server.Tools.ExecuteSql(CliHarness.Secret, "SELECT 1", progress, TestContext.Current.CancellationToken);
        Assert.Empty(progress.Sent);
    }
}
