using DbRouter.Cli.Mcp;
using DbRouter.Core.Queries;
using ModelContextProtocol.Protocol;

namespace DbRouter.Cli.Tests;

public class ToolCallPipelineTests
{
    private readonly StringWriter _log = new() { NewLine = "\n" };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ToolCallPipeline Pipeline(QueryOptions options) => new(options, _log, TimeProvider.System);

    private static string Text(CallToolResult result) => ((TextContentBlock)result.Content.Single()).Text;

    [Fact]
    public async Task Runs_at_most_the_configured_number_at_once()
    {
        using var pipeline = Pipeline(new QueryOptions { MaxConcurrency = 3 });
        var (running, most) = (0, 0);
        var gate = new object();
        var calls = Enumerable.Range(0, 12).Select(_ => pipeline.RunAsync(
            "t",
            null,
            null,
            async token =>
            {
                lock (gate)
                {
                    most = Math.Max(most, ++running);
                }

                await Task.Delay(30, token);
                lock (gate)
                {
                    running--;
                }

                return new ToolOutput("done", 0);
            },
            Token));
        Assert.All(await Task.WhenAll(calls), r => Assert.Equal("done", Text(r)));
        Assert.Equal(3, most);
    }

    [Fact]
    public async Task Waiting_for_a_turn_counts_against_the_timeout()
    {
        using var pipeline = Pipeline(new QueryOptions { MaxConcurrency = 1, TimeoutSeconds = 1 });
        var release = new TaskCompletionSource();
        var ignoresTimeout = pipeline.RunAsync("slow", null, null, async _ =>
        {
            await release.Task;
            return new ToolOutput("late", 0);
        }, Token);

        var waiting = await pipeline.RunAsync("waiting", null, null, _ => throw new InvalidOperationException("Must not start."), Token);
        Assert.True(waiting.IsError);
        Assert.Equal("The request did not finish in 1 seconds and was cancelled.", Text(waiting));
        Assert.Contains("waiting connection=- ", _log.ToString(), StringComparison.Ordinal);
        Assert.Contains("outcome=Timeout", _log.ToString(), StringComparison.Ordinal);

        release.SetResult();
        Assert.Equal("late", Text(await ignoresTimeout));
    }

    [Fact]
    public async Task A_query_stopped_by_the_limit_says_that_the_connection_works()
    {
        using var pipeline = Pipeline(new QueryOptions { TimeoutSeconds = 1 });
        var result = await pipeline.RunAsync("execute_sql", "a", "SELECT 1", async token =>
        {
            try
            {
                await Task.Delay(Timeout.Infinite, token);
            }
            catch (OperationCanceledException)
            {
                throw new QueryStoppedException(token);
            }

            return new ToolOutput("never", 0);
        }, Token);
        Assert.True(result.IsError);
        Assert.Equal(
            "The request did not finish in 1 seconds and was cancelled. " + QueryStoppedException.Hint, Text(result));
    }

    [Fact]
    public async Task Waiting_for_the_developer_takes_no_turn_and_has_no_timeout()
    {
        using var pipeline = Pipeline(new QueryOptions { MaxConcurrency = 1, TimeoutSeconds = 1 });
        var answer = new TaskCompletionSource();
        var waiting = pipeline.RunAsync("add_connection", "a", null, async token =>
        {
            await answer.Task.WaitAsync(token);
            return new ToolOutput("no", 0) { IsError = true, Outcome = "Cancelled" };
        }, Token, waitsForDeveloper: true);

        Assert.Equal("done", Text(await pipeline.RunAsync("query", null, null, _ => Task.FromResult(new ToolOutput("done", 0)), Token)));
        await Task.Delay(1200, Token);
        Assert.False(waiting.IsCompleted);

        answer.SetResult();
        Assert.True((await waiting).IsError);
        Assert.Contains("add_connection connection=a ", _log.ToString(), StringComparison.Ordinal);
        Assert.Contains("outcome=Cancelled", _log.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_call_gives_its_turn_back()
    {
        using var pipeline = Pipeline(new QueryOptions { MaxConcurrency = 1, TimeoutSeconds = 5 });
        for (var i = 0; i < 3; i++)
        {
            var result = await pipeline.RunAsync("t", null, null, _ => throw new QueryException(QueryErrorKind.StoreError, "Safe text."), Token);
            Assert.Equal((true, "Safe text."), (result.IsError, Text(result)));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Leaves_one_log_line_with_the_sql_only_if_asked(bool logSql)
    {
        using var pipeline = Pipeline(new QueryOptions { LogSql = logSql });
        await pipeline.RunAsync("execute_sql", "clientA_dev", "SELECT 1\nforged line", _ => Task.FromResult(new ToolOutput("x", 7)), Token);
        Assert.Matches(
            @"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{3}Z execute_sql connection=clientA_dev duration=\d+ms rows=7 outcome=ok"
            + (logSql ? @" sql=SELECT 1\?forged line" : "") + @"\n$",
            _log.ToString());
    }

    [Fact]
    public async Task Text_that_is_not_a_name_is_not_logged()
    {
        using var pipeline = Pipeline(new QueryOptions());
        await pipeline.RunAsync("t", "Password=sentinel", null, _ => Task.FromResult(new ToolOutput("x", 0)), Token);
        Assert.Contains("connection=(not a name) ", _log.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancelling_from_the_agent_is_passed_on()
    {
        using var pipeline = Pipeline(new QueryOptions());
        using var source = new CancellationTokenSource();
        var call = pipeline.RunAsync("t", null, null, async token =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new ToolOutput("x", 0);
        }, source.Token);
        await source.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        Assert.Contains("outcome=Cancelled", _log.ToString(), StringComparison.Ordinal);
    }
}
