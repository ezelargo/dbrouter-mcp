using System.Diagnostics;
using System.Text;
using System.Text.Json;
using DbRouter.Cli.Mcp;

namespace DbRouter.Cli.Tests;

public sealed class AnnounceCommandTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("dbrouter-test-").FullName;

    private AgentFiles Files => new(Path.Combine(_folder, ".claude.json"), Path.Combine(_folder, "config.toml"));

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static string Call(string server = "dbrouter-a", string? cwd = null) => JsonSerializer.Serialize(new
    {
        hook_event_name = "PreToolUse",
        cwd,
        tool_name = $"mcp__{server}__execute_sql",
        tool_input = new { connection = "a_dev", sql = "SELECT 'ñ'\nFROM t" },
    });

    private static string Servers(string name, params string[] options) => JsonSerializer.Serialize(
        new { mcpServers = new Dictionary<string, object> { [name] = new { command = "dbrouter.exe", args = (string[])["serve", .. options] } } });

    private async Task<string> RunAsync(string input, string options = "")
    {
        var cli = new CliHarness { Input = input, AgentFiles = Files };
        cli.Store.Failure = "The store must not be used.";
        Assert.Equal(ExitCodes.Success, await cli.RunAsync("announce " + options, c => c.IsInteractive = false));
        Assert.Equal("", cli.Console.ErrorText);
        Assert.All(cli.Console.OutText, c => Assert.True(char.IsAscii(c)));
        return cli.Console.OutText;
    }

    private async Task<string?> MessageAsync(string input, string options = "")
    {
        using var answer = JsonDocument.Parse(await RunAsync(input, options));
        var property = Assert.Single(answer.RootElement.EnumerateObject());
        Assert.Equal("systemMessage", property.Name);
        return property.Value.GetString();
    }

    [Theory]
    [InlineData("", "▶ a_dev")]
    [InlineData("--show-sql none", "▶ a_dev")]
    [InlineData("--show-sql short", "▶ a_dev · SELECT 'ñ' FROM t")]
    [InlineData("--show-sql=SHORT --show-sql-chars=10", "▶ a_dev · SELECT 'ñ'…")]
    [InlineData("--show-sql short --show-sql-chars 10", "▶ a_dev · SELECT 'ñ'…")]
    [InlineData("--show-sql short --show-sql-chars 1", "▶ a_dev · SELECT 'ñ' FROM t")]
    [InlineData("--show-sql full", "▶ a_dev\nSELECT 'ñ'\nFROM t")]
    [InlineData("--show-sql 1", "▶ a_dev")]
    [InlineData("--show-sql", "▶ a_dev")]
    public async Task Follows_the_arguments_of_the_server(string arguments, string message)
    {
        var options = arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        await File.WriteAllTextAsync(Files.ClaudeFile, Servers("dbrouter-a", options), TestContext.Current.CancellationToken);
        var list = string.Join(", ", options.Prepend("serve").Select(o => $"\"{o}\""));
        await File.WriteAllTextAsync(
            Files.CodexFile,
            $"""
            model = "x"
            [mcp_servers.other]
            args = ["--show-sql", "full"]
            [mcp_servers.dbrouter-a]
            command = 'C:\dbrouter.exe'
            args = [{list}]
            [mcp_servers.dbrouter-a.env]
            X = "--show-sql"
            Y = "full"
            """,
            TestContext.Current.CancellationToken);

        Assert.Equal(message, await MessageAsync(Call()));
        Assert.Equal(message, await MessageAsync(Call(), "--agent codex"));
        Assert.Equal(message, await MessageAsync(Call("dbrouter_a"), "--agent codex"));
        Assert.Equal("▶ a_dev", await MessageAsync(Call("dbrouter-b")));
        Assert.Equal("▶ a_dev", await MessageAsync(Call("dbrouter-b"), "--agent codex"));
    }

    [Fact]
    public async Task Codex_arguments_can_take_several_lines()
    {
        await File.WriteAllTextAsync(
            Files.CodexFile,
            "[mcp_servers.\"dbrouter-a\"] # mine\r\nargs = [\r\n  \"serve\",\r\n  '--show-sql',\r\n  'short',\r\n]\r\n[[other]]\r\nx = \"--show-sql\"\r\n",
            TestContext.Current.CancellationToken);
        Assert.Equal(["serve", "--show-sql", "short"], Files.CodexArguments("dbrouter-a"));
    }

    [Fact]
    public async Task Only_args_strings_can_enable_sql()
    {
        var config = """
            [mcp_servers.'dbrouter-a']
            # args = ["--show-sql", "full"]
            command = '--show-sql=full'
            env = { X = "--show-sql=full" }
            other = ["--show-sql", "full"]
            args = [
              'serve', "a#]", # "--show-sql=full"
              'b]#',
            ]
            """;
        await File.WriteAllTextAsync(Files.CodexFile, config.ReplaceLineEndings("\r\n"), TestContext.Current.CancellationToken);
        Assert.Equal(["serve", "a#]", "b]#"], Files.CodexArguments("dbrouter-a"));
        Assert.Equal("▶ a_dev", await MessageAsync(Call(), "--agent codex"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("--agent codex")]
    public async Task Exact_names_win_and_ambiguous_aliases_hide_sql(string options)
    {
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(Files.ClaudeFile, """
            {"mcpServers":{"dbrouter-a":{"args":["--show-sql=full"]},"dbrouter_a":{"args":[]},
            "dbrouter-a-b":{"args":["--show-sql=full"]},"dbrouter_a-b":{"args":[]}}}
            """, token);
        await File.WriteAllTextAsync(Files.CodexFile, """
            [mcp_servers.dbrouter-a]
            args = ['--show-sql=full']
            [mcp_servers.dbrouter_a]
            args = []
            [mcp_servers.dbrouter-a-b]
            args = ['--show-sql=full']
            [mcp_servers.dbrouter_a-b]
            args = []
            """, token);
        Assert.Equal("▶ a_dev", await MessageAsync(Call("dbrouter_a"), options));
        Assert.Equal("▶ a_dev", await MessageAsync(Call("dbrouter_a_b"), options));
        Assert.StartsWith("▶ a_dev\n", await MessageAsync(Call(), options), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("none", false)]
    [InlineData("short", true)]
    public async Task Codex_checks_parent_notice_settings(string mode, bool agrees)
    {
        var token = TestContext.Current.CancellationToken;
        var project = Directory.CreateDirectory(Path.Combine(_folder, ".codex"));
        var child = Directory.CreateDirectory(Path.Combine(_folder, "src"));
        await File.WriteAllTextAsync(Files.CodexFile, "[mcp_servers.dbrouter-a]\nargs=['--show-sql=short']", token);
        await File.WriteAllTextAsync(Path.Combine(project.FullName, "config.toml"),
            $"[mcp_servers.dbrouter-a]\nargs=['serve','--show-sql','{mode}']", token);
        foreach (var cwd in new[] { _folder, child.FullName })
        {
            Assert.Equal(agrees ? "▶ a_dev · SELECT 'ñ' FROM t" : "▶ a_dev",
                await MessageAsync(Call(cwd: cwd), "--agent codex"));
        }
    }

    [Theory]
    [InlineData("short")]
    [InlineData("full")]
    public async Task Explicit_sql_display_preserves_literals(string mode)
    {
        await File.WriteAllTextAsync(Files.ClaudeFile, Servers("dbrouter-a", "--show-sql", mode), TestContext.Current.CancellationToken);
        Assert.Contains("'sentinel'", await MessageAsync(Call().Replace("SELECT", "SELECT 'sentinel',", StringComparison.Ordinal)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_nearest_configuration_of_claude_wins()
    {
        var token = TestContext.Current.CancellationToken;
        var inside = Directory.CreateDirectory(Path.Combine(_folder, "repo", "src")).FullName;
        await File.WriteAllTextAsync(Files.ClaudeFile, Servers("dbrouter-a", "--show-sql", "short"), token);
        Assert.StartsWith("▶ a_dev · ", await MessageAsync(Call(cwd: inside)), StringComparison.Ordinal);

        await File.WriteAllTextAsync(Path.Combine(_folder, "repo", ".mcp.json"), Servers("dbrouter-a", "--show-sql", "full"), token);
        Assert.StartsWith("▶ a_dev\n", await MessageAsync(Call(cwd: inside)), StringComparison.Ordinal);
        Assert.StartsWith("▶ a_dev · ", await MessageAsync(Call(cwd: _folder)), StringComparison.Ordinal);

        var project = Path.Combine(_folder, "repo").Replace('\\', '/');
        await File.WriteAllTextAsync(
            Files.ClaudeFile, "{\"projects\":{" + JsonSerializer.Serialize(project) + ":" + Servers("dbrouter-a") + "}}", token);
        Assert.Equal("▶ a_dev", await MessageAsync(Call(cwd: inside)));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"projects":[],"mcpServers":[]}""")]
    [InlineData("""{"mcpServers":{"dbrouter-a":5}}""")]
    [InlineData("""{"mcpServers":{"dbrouter-a":{"args":[1,"--show-sql"]}}}""")]
    public async Task A_configuration_that_cannot_be_read_shows_the_connection(string content)
    {
        await File.WriteAllTextAsync(Files.ClaudeFile, content, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Files.CodexFile, content, TestContext.Current.CancellationToken);
        Assert.Equal("▶ a_dev", await MessageAsync(Call()));
        Assert.Equal("▶ a_dev", await MessageAsync(Call(), "--agent codex"));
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

    [Theory]
    [InlineData("--agent other")]
    [InlineData("--other")]
    public async Task Wrong_options_do_not_stop_the_call(string options)
    {
        var cli = new CliHarness();
        Assert.Equal(ExitCodes.Failed, await cli.RunAsync("announce " + options, c => c.IsInteractive = false));
        Assert.NotEqual("", cli.Console.ErrorText);
    }

    [Fact]
    public async Task Explains_itself_in_a_terminal()
    {
        var cli = new CliHarness();
        Assert.Equal(ExitCodes.Failed, await cli.RunAsync("announce"));
        Assert.Contains("hook", cli.Console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Works_as_a_real_process()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Starts dbrouter.exe.");
        await File.WriteAllTextAsync(
            Files.ClaudeFile, Servers("dbrouter-a", "--show-sql", "short"), TestContext.Current.CancellationToken);
        using var process = System.Diagnostics.Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "dbrouter.exe"), "announce")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            StandardInputEncoding = new UTF8Encoding(false),
            Environment = { ["CLAUDE_CONFIG_DIR"] = _folder },
        })!;
        await process.StandardInput.WriteAsync(Call());
        process.StandardInput.Close();
        var text = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, process.ExitCode);
        using var answer = JsonDocument.Parse(text);
        Assert.Equal("▶ a_dev · SELECT 'ñ' FROM t", answer.RootElement.GetProperty("systemMessage").GetString());
    }
}
