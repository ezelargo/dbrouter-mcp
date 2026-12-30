using DbRouter.Cli.Mcp.Management;
using DbRouter.Core.Names;
using DbRouter.TestSupport;

namespace DbRouter.Cli.Tests.Management;

public sealed class ManagementToolsTests : IDisposable
{
    private const string Cancelled = "The developer cancelled. Nothing was changed.";

    private readonly ManagementHarness _server = new();

    private FakeConsole Console => _server.Console;

    public void Dispose() => _server.Dispose();

    [Fact]
    public async Task Pasting_the_string_adds_a_read_only_connection()
    {
        Console.Answer(CliHarness.Secret);
        Assert.Equal(
            "Saved connection 'clientA_dev' (tenant clientA, sqlserver, dev, read-only).",
            await _server.AddAsync("clientA_dev", tenant: "clientA"));

        Assert.Equal(ExitCodes.Success, await _server.Window);
        Assert.Contains("sentinel-pass", _server.Content("clientA_dev"), StringComparison.Ordinal);
        Assert.Equal(
            """
            DB Router - add a connection

              Profile      companyA
              Connection   clientA_dev
              Tenant       clientA
              Environment  dev
              Access       read-only

            Connection string (not shown; Ctrl+C cancels): 

            Saved.

            """.ReplaceLineEndings("\n"),
            Console.ErrorText);
        Assert.Contains("add_connection connection=clientA_dev ", _server.Log, StringComparison.Ordinal);
        Assert.Contains("outcome=Saved", _server.Log, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("yes", true)]
    [InlineData(" YES ", true)]
    [InlineData("y", false)]
    [InlineData("", false)]
    public async Task Writable_needs_the_whole_word(string answer, bool saved)
    {
        Console.Answer(CliHarness.Secret).Answer(answer);
        var text = await _server.AddAsync("clientA_dev", writable: true, fails: !saved);

        Assert.Contains("READ-WRITE: the agent will be able to change data", Console.ErrorText, StringComparison.Ordinal);
        Assert.Equal(saved ? "Saved connection 'clientA_dev' (no tenant, sqlserver, dev, read-write)." : Cancelled, text);
        Assert.Equal(saved ? 1 : 0, _server.Store.Targets.Count());
    }

    [Fact]
    public async Task Existing_connection_is_replaced_only_when_asked_and_confirmed()
    {
        _server.Given("clientA_dev");
        var before = _server.Content("clientA_dev");
        Assert.Equal(
            "Connection 'clientA_dev' already exists. Set replace to true to replace it.",
            await _server.AddAsync("CLIENTA_DEV", fails: true));
        Assert.Equal(0, _server.Opened);

        Console.Answer("Server=other-host").Answer("no");
        Assert.Equal(Cancelled, await _server.AddAsync("clientA_dev", "test", replace: true, fails: true));
        Assert.Equal(before, _server.Content("clientA_dev"));

        _server.Console = new FakeConsole().Answer("Server=other-host").Answer("yes");
        await _server.AddAsync("CLIENTA_DEV", "test", replace: true);
        Assert.Contains("REPLACE", Console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("  Now          no tenant, sqlserver, dev, read-only\n", Console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("  Environment  test\n", Console.ErrorText, StringComparison.Ordinal);
        Assert.Equal(["DBRouter:companyA:clientA_dev"], _server.Store.Targets);
        Assert.Contains("other-host", _server.Content("clientA_dev"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Removes_only_after_the_whole_word()
    {
        _server.Given("clientA_dev");
        Console.Answer("y");
        Assert.Equal(Cancelled, await _server.RemoveAsync("clientA_dev", fails: true));
        Assert.Single(_server.Store.Targets);

        _server.Console = new FakeConsole().Answer("yes");
        Assert.Equal("Removed connection 'clientA_dev'.", await _server.RemoveAsync("CLIENTA_dev"));
        Assert.Contains("REMOVE a connection", Console.ErrorText, StringComparison.Ordinal);
        Assert.Empty(_server.Store.Targets);
    }

    [Fact]
    public async Task Removing_an_unknown_name_lists_the_existing_ones()
    {
        Assert.Equal("Connection 'x' does not exist. Existing connections: none", await _server.RemoveAsync("x", fails: true));
        _server.Given("b");
        _server.Given("a", "prod");
        Assert.Equal("Connection 'x' does not exist. Existing connections: a, b", await _server.RemoveAsync("x", fails: true));
        Assert.Equal(0, _server.Opened);
    }

    [Fact]
    public async Task A_wrong_string_can_be_typed_again()
    {
        Console.Answer("sentinel").Answer("Database=sentinel").Answer(CliHarness.Secret);
        await _server.AddAsync("clientA_dev");
        Assert.Contains("does not name a server", Console.ErrorText, StringComparison.Ordinal);
        Assert.Single(_server.Store.Targets);
    }

    [Fact]
    public async Task Keys_typed_before_the_window_was_ready_are_dropped()
    {
        _server.Given("clientA_dev");
        Console.Answer("yes").BeforeReady().Answer("no");
        Assert.Equal(Cancelled, await _server.RemoveAsync("clientA_dev", fails: true));
        Assert.Single(_server.Store.Targets);
    }

    [Fact]
    public async Task Control_c_cancels()
    {
        Console.Type("Server=sentinel").ControlC();
        Assert.Equal(Cancelled, await _server.AddAsync("clientA_dev", fails: true));
        Assert.Empty(_server.Store.Targets);
    }

    [Theory]
    [InlineData("Password=sentinel", "dev", null, "connection name")]
    [InlineData("a", "sentinel sentinel", null, "environment")]
    [InlineData("a", "dev", "sentinel;", "tenant")]
    public async Task Invalid_names_open_no_window_and_are_not_repeated(string name, string environment, string? tenant, string what)
    {
        Assert.StartsWith($"Not a valid {what}.", await _server.AddAsync(name, environment, tenant, fails: true), StringComparison.Ordinal);
        Assert.Equal(0, _server.Opened);
    }

    /// <summary>The harness checks the answers, the log and the window for the sentinel.</summary>
    [Theory]
    [InlineData("Server=x;sentinelKey=1", false)]
    [InlineData("sentinel", false)]
    [InlineData("User Id=sentinel;Password=sentinel", false)]
    [InlineData("Server=x;Password=sentinel{long}", false)]
    [InlineData("Server=x;User Id=sentinel;Password=sentinel;Application Name=sentinel", true)]
    public async Task No_secret_leaves_the_window(string secret, bool valid)
    {
        secret = secret.Replace("{long}", new string('x', 3000), StringComparison.Ordinal);
        foreach (var replace in (bool[])[false, true])
        {
            _server.Console = new FakeConsole().Answer(secret);
            _ = valid ? Console.Answer("yes") : Console.ControlC();
            await _server.AddAsync("a", writable: true, replace: replace, fails: !valid);
        }

        _server.Given("b");
        _server.Console = new FakeConsole().Answer("Password=sentinel");
        await _server.RemoveAsync("b", fails: true);
    }

    [Fact]
    public async Task Nothing_changes_without_the_developer()
    {
        _server.Given("a");
        var before = _server.Content("a");
        foreach (var (writable, replace) in (IEnumerable<(bool, bool)>)[(false, false), (true, false), (false, true), (true, true)])
        {
            foreach (var name in (string[])["a", "b"])
            {
                _server.Console = new FakeConsole().ControlC();
                await _server.AddAsync(name, writable: writable, replace: replace, fails: true);
            }
        }

        _server.Console = new FakeConsole().ControlC();
        await _server.RemoveAsync("a", fails: true);
        Assert.Equal(["DBRouter:companyA:a"], _server.Store.Targets);
        Assert.Equal(before, _server.Content("a"));
    }

    [Fact]
    public async Task Another_environment_can_be_managed_and_the_agent_is_told()
    {
        using var server = new ManagementHarness(environment: "dev");
        server.Console.Answer(CliHarness.Secret);
        Assert.EndsWith(
            " This server only serves the environment 'dev', so it does not list this connection.",
            await server.AddAsync("clientA_prod", "prod"),
            StringComparison.Ordinal);
        server.Console = new FakeConsole().Answer("yes");
        await server.RemoveAsync("clientA_prod");
        Assert.Empty(server.Store.Targets);
    }

    [Fact]
    public async Task A_failure_of_the_store_is_reported_from_either_side()
    {
        _server.Store.Failure = "Could not read the store.";
        Assert.Equal("Could not read the store.", await _server.AddAsync("a", fails: true));
        Assert.Equal(0, _server.Opened);

        ManagementHarness? late = null;
        late = new ManagementHarness(open: pipe =>
        {
            late!.Store.Failure = "Could not write the store.";
            _ = Task.Run(() => Commands.WindowCommand.RunAsync(
                new CliServices { Console = new FakeConsole(), Store = late.Store, Validators = [], IsWindows = true },
                pipe,
                TimeSpan.Zero,
                CancellationToken.None));
        });
        using (late)
        {
            Assert.Equal("Could not write the store. Nothing was changed.", await late.AddAsync("a", fails: true));
        }
    }

    [Fact]
    public async Task Without_a_window_the_agent_gets_the_command()
    {
        using var server = new ManagementHarness(open: _ => throw new System.ComponentModel.Win32Exception());
        Assert.Equal(
            "The window could not be opened. Ask the developer to run: "
            + "dbrouter connections add a --profile companyA --env dev --tenant t --writable",
            await server.AddAsync("a", tenant: "t", writable: true, fails: true));
    }

    [Fact]
    public async Task A_slow_developer_does_not_block_the_agent_and_can_still_finish()
    {
        using var server = new ManagementHarness(patience: TimeSpan.FromSeconds(1));
        var console = server.Console;
        Assert.StartsWith("The window is still open", await server.AddAsync("a"), StringComparison.Ordinal);

        // One window at a time.
        Assert.StartsWith("Another confirmation window is open.", await server.AddAsync("b", fails: true), StringComparison.Ordinal);
        Assert.Equal(1, server.Opened);

        console.Answer(CliHarness.Secret);
        Assert.Equal(ExitCodes.Success, await server.Window);
        Assert.Equal(["DBRouter:companyA:a"], server.Store.Targets);

        server.Console = new FakeConsole().Answer(CliHarness.Secret);
        await server.AddAsync("b");
    }

    [Fact]
    public async Task Cancelling_the_call_closes_the_window_without_changes()
    {
        _server.Given("a");
        using var source = new CancellationTokenSource();
        var call = _server.Tools.RemoveConnection("a", source.Token);
        while (!Console.ErrorText.Contains("Type yes", StringComparison.Ordinal))
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        await source.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _server.Window);
        Console.Answer("yes");
        Assert.Single(_server.Store.Targets);
    }

    [Fact]
    public async Task An_unanswered_window_expires()
    {
        // Shorter than the settings allow, so that the test does not take half a minute.
        using var window = new ConfirmationWindow(
            pipe => _ = AnswerAsync(pipe, new ChangeOutcome(ChangeResult.Expired).ToJson()), TimeSpan.FromSeconds(20));
        var outcome = await window.AskAsync(
            new ChangeRequest
            {
                Action = ChangeAction.Remove, Profile = Name.Create("p"), Connection = Name.Create("c"), DeadlineSeconds = 30,
            },
            TestContext.Current.CancellationToken);
        Assert.Equal(ChangeResult.Expired, outcome.Result);

        // A window that goes away without an answer.
        using var closed = new ConfirmationWindow(pipe => _ = AnswerAsync(pipe, null), TimeSpan.FromSeconds(20));
        outcome = await closed.AskAsync(
            new ChangeRequest
            {
                Action = ChangeAction.Remove, Profile = Name.Create("p"), Connection = Name.Create("c"), DeadlineSeconds = 30,
            },
            TestContext.Current.CancellationToken);
        Assert.Equal(ChangeResult.Closed, outcome.Result);
    }

    private static async Task AnswerAsync(string name, string? answer)
    {
        await using var pipe = new System.IO.Pipes.NamedPipeClientStream(
            ".", name, System.IO.Pipes.PipeDirection.InOut, System.IO.Pipes.PipeOptions.Asynchronous);
        await pipe.ConnectAsync();
        using var reader = new StreamReader(pipe, leaveOpen: true);
        await reader.ReadLineAsync();
        if (answer is not null)
        {
            await pipe.WriteAsync(System.Text.Encoding.UTF8.GetBytes(answer + "\n"));
        }
    }
}
