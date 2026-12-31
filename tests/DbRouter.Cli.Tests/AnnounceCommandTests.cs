using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace DbRouter.Cli.Tests;

public class AnnounceCommandTests
{
    private static async Task<string> RunAsync(string input)
    {
        var cli = new CliHarness { Input = input };
        cli.Store.Failure = "The store must not be used.";
        Assert.Equal(ExitCodes.Success, await cli.RunAsync("announce", c => c.IsInteractive = false));
        Assert.Equal("", cli.Console.ErrorText);
        return cli.Console.OutText;
    }

    [Fact]
    public async Task Shows_only_the_connection()
    {
        var text = await RunAsync(
            """{"hook_event_name":"PreToolUse","tool_name":"mcp__x__execute_sql","tool_input":{"connection":"clientA_dev","sql":"SELECT 'sentinel ñ'"}}""");
        Assert.All(text, c => Assert.True(char.IsAscii(c)));
        using var answer = JsonDocument.Parse(text);
        var property = Assert.Single(answer.RootElement.EnumerateObject());
        Assert.Equal("systemMessage", property.Name);
        Assert.Equal("▶ clientA_dev", property.Value.GetString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"tool_input":null}""")]
    [InlineData("""{"tool_input":{"tenant":"clientA"}}""")]
    [InlineData("""{"tool_input":{"connection":5}}""")]
    [InlineData("""{"tool_input":{"connection":"\ud800"}}""")]
    [InlineData("""{"tool_input":{"connection":"Server=x;Password=sentinel"}}""")]
    public async Task Says_nothing_without_a_connection_name(string input) => Assert.Equal("", await RunAsync(input));

    [Fact]
    public async Task Explains_itself_in_a_terminal()
    {
        var cli = new CliHarness();
        Assert.Equal(ExitCodes.InvalidUsage, await cli.RunAsync("announce"));
        Assert.Contains("hook", cli.Console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Works_as_a_real_process()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Starts dbrouter.exe.");
        using var process = System.Diagnostics.Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "dbrouter.exe"), "announce")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            StandardInputEncoding = new UTF8Encoding(false),
        })!;
        await process.StandardInput.WriteAsync("""{"tool_input":{"connection":"clientA_dev","sql":"ñ"}}""");
        process.StandardInput.Close();
        var text = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, process.ExitCode);
        Assert.Contains("clientA_dev", text, StringComparison.Ordinal);
    }
}
