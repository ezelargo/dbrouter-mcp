using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using DbRouter.Core.Names;
using DbRouter.Stores.WindowsCredentialManager;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace DbRouter.Cli.Tests.Process;

/// <summary>Starts the real program, as an agent does, over temporary profiles of a test namespace.</summary>
[SupportedOSPlatform("windows")]
public sealed class ServeProcessTests : IAsyncLifetime
{
    private const string TestNamespace = "DBRouterTestServe";

    private static readonly string Program = Path.Combine(AppContext.BaseDirectory, "dbrouter.exe");

    private readonly WindowsCredentialStore _store = new(TestNamespace);
    private readonly Name _companyA = Name.Create("a" + Guid.NewGuid().ToString("N"));
    private readonly Name _companyB = Name.Create("b" + Guid.NewGuid().ToString("N"));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Needs Windows Credential Manager.");
        await AddAsync(_companyA, "a_dev", "dev");
        await AddAsync(_companyA, "a_prod", "prod");
        await AddAsync(_companyB, "b_dev", "dev");
    }

    public async ValueTask DisposeAsync()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        foreach (var profile in (Name[])[_companyA, _companyB])
        {
            foreach (var entry in await _store.ReadProfileAsync(profile, null, CancellationToken.None))
            {
                await _store.DeleteAsync(entry.Target, CancellationToken.None);
            }
        }
    }

    // Writable, and to a port where nobody listens: a test that got through would fail differently.
    private Task AddAsync(Name profile, string name, string environment) => _store.WriteAsync(
        profile,
        Name.Create(name),
        Encoding.UTF8.GetBytes(
            $$"""{"formatVersion":1,"engine":"sqlserver","environment":"{{environment}}","readOnly":false,"connectionString":"Server=127.0.0.1,1;Password=sentinel;Connect Timeout=1"}"""),
        Token);

    private static Task<McpClient> StartAsync(Name profile, params string[] options) => McpClient.CreateAsync(
        new StdioClientTransport(new StdioClientTransportOptions
        {
            Command = Program,
            Arguments = ["serve", "--store", "windows", "--profile", profile.Value, .. options],
            EnvironmentVariables = new Dictionary<string, string?> { ["DBROUTER_TEST_NAMESPACE"] = TestNamespace },
        }),
        cancellationToken: Token);

    private static async Task<string> CallAsync(McpClient client, string tool, params (string Name, object? Value)[] arguments)
    {
        var result = await client.CallToolAsync(tool, arguments.ToDictionary(a => a.Name, a => a.Value), cancellationToken: Token);
        return Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
    }

    [Fact]
    public async Task Offers_exactly_four_tools_and_none_touches_the_store()
    {
        var before = await SnapshotAsync();
        await using var client = await StartAsync(_companyA);
        Assert.Equal("dbrouter", client.ServerInfo?.Name);

        var tools = await client.ListToolsAsync(cancellationToken: Token);
        Assert.All(tools, t => Assert.DoesNotContain("progress", t.ProtocolTool.InputSchema.GetRawText(), StringComparison.OrdinalIgnoreCase));
        Assert.Equal(["execute_sql", "list_connections", "list_schemas", "list_tables"], tools.Select(t => t.Name).Order());

        Assert.Contains("a_dev", await CallAsync(client, "list_connections"), StringComparison.Ordinal);
        foreach (var tool in (string[])["list_schemas", "list_tables"])
        {
            Assert.StartsWith("Could not connect", await CallAsync(client, tool, ("connection", "a_dev")), StringComparison.Ordinal);
        }

        Assert.StartsWith(
            "Could not connect",
            await CallAsync(client, "execute_sql", ("connection", "a_dev"), ("sql", "DELETE FROM t")),
            StringComparison.Ordinal);
        Assert.Equal(before, await SnapshotAsync());
    }

    [Theory]
    [InlineData("none", "▶ a_dev")]
    [InlineData("short", "▶ a_dev · SELECT 'ñ' FROM t")]
    [InlineData("full", "▶ a_dev\nSELECT 'ñ'\nFROM t")]
    public async Task The_agent_receives_the_notice_of_each_call(string show, string message)
    {
        await using var client = await StartAsync(_companyA, "--show-sql", show);
        var notice = new Notice();
        await client.CallToolAsync(
            "execute_sql",
            new Dictionary<string, object?> { ["connection"] = "a_dev", ["sql"] = "SELECT 'ñ'\nFROM t" },
            notice,
            cancellationToken: Token);
        Assert.Equal(message, await notice.Message.Task.WaitAsync(TimeSpan.FromSeconds(10), Token));
    }

    [Fact]
    public async Task Instances_side_by_side_see_only_their_own_connections()
    {
        await using var dev = await StartAsync(_companyA, "--env", "dev");
        await using var prod = await StartAsync(_companyA, "--env", "prod", "--read-only");
        await using var other = await StartAsync(_companyB);

        var lists = await Task.WhenAll(new[] { dev, prod, other }.Select(c => CallAsync(c, "list_connections")));
        Assert.Equal(["a_dev"], NamesIn(lists[0]));
        Assert.Equal(["a_prod"], NamesIn(lists[1]));
        Assert.Equal(["b_dev"], NamesIn(lists[2]));

        Assert.Equal(
            "Connection 'a_prod' does not exist here. Valid names: a_dev",
            await CallAsync(dev, "execute_sql", ("connection", "a_prod"), ("sql", "SELECT 1")));

        // Stored as writable; the switch of the instance wins.
        Assert.Equal(
            "Connection 'a_prod' is read-only. Refused: DELETE statement.",
            await CallAsync(prod, "execute_sql", ("connection", "a_prod"), ("sql", "DELETE FROM t")));
        Assert.All(await prod.ListToolsAsync(cancellationToken: Token), t => Assert.True(t.ProtocolTool.Annotations?.ReadOnlyHint));
        Assert.Contains(await dev.ListToolsAsync(cancellationToken: Token), t => t.ProtocolTool.Annotations?.DestructiveHint == true);
    }

    [Fact]
    public async Task Management_tools_are_offered_only_when_asked_for()
    {
        await using var client = await StartAsync(_companyA, "--manage");
        Assert.Equal(
            ["add_connection", "execute_sql", "list_connections", "list_schemas", "list_tables", "remove_connection"],
            (await client.ListToolsAsync(cancellationToken: Token)).Select(t => t.Name).Order());
        Assert.Contains("add_connection", client.ServerInstructions, StringComparison.Ordinal);

        // Refused before any window opens.
        Assert.Equal(
            "Connection 'a_dev' already exists. Set replace to true to replace it.",
            await CallAsync(client, "add_connection", ("name", "A_DEV"), ("environment", "dev")));
    }

    [Fact]
    public async Task Changes_are_seen_without_a_restart()
    {
        await using var client = await StartAsync(_companyB);
        Assert.Equal(["b_dev"], NamesIn(await CallAsync(client, "list_connections")));

        await AddAsync(_companyB, "b_new", "dev");
        Assert.Equal(["b_dev", "b_new"], await NamesWhenAsync(client, 2));

        await _store.DeleteAsync($"{TestNamespace}:{_companyB}:b_dev", Token);
        Assert.Equal(["b_new"], await NamesWhenAsync(client, 1));
    }

    [Fact]
    public async Task Is_ready_in_time_and_writes_only_protocol_messages_to_standard_output()
    {
        var watch = Stopwatch.StartNew();
        using var process = System.Diagnostics.Process.Start(new ProcessStartInfo(
            Program, ["serve", "--store", "windows", "--profile", _companyA.Value, "--log-sql"])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            Environment = { ["DBROUTER_TEST_NAMESPACE"] = TestNamespace },
        })!;
        var errors = process.StandardError.ReadToEndAsync(Token);

        await process.StandardInput.WriteLineAsync(
            """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""");
        var lines = new List<string?> { await process.StandardOutput.ReadLineAsync(Token) };
        var ready = watch.Elapsed;

        await process.StandardInput.WriteLineAsync("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
        await process.StandardInput.WriteLineAsync(
            """{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"execute_sql","arguments":{"connection":"a_dev","sql":"SELECT 1"}}}""");
        lines.Add(await process.StandardOutput.ReadLineAsync(Token));
        await process.StandardInput.WriteLineAsync("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"missing_tool"}}""");
        lines.Add(await process.StandardOutput.ReadLineAsync(Token));
        process.StandardInput.Close();
        lines.AddRange((await process.StandardOutput.ReadToEndAsync(Token)).Split('\n', StringSplitOptions.RemoveEmptyEntries));
        await process.WaitForExitAsync(Token);

        Assert.Equal(0, process.ExitCode);
        Assert.All(lines, line => Assert.Equal("2.0", JsonDocument.Parse(line!).RootElement.GetProperty("jsonrpc").GetString()));
        Assert.Contains("outcome=Unreachable sql=SELECT 1", await errors, StringComparison.Ordinal);
        Assert.DoesNotContain("sentinel", string.Concat(lines) + await errors, StringComparison.Ordinal);
        Assert.InRange(ready, TimeSpan.Zero, TimeSpan.FromSeconds(2));
    }

    private sealed class Notice : IProgress<ProgressNotificationValue>
    {
        public TaskCompletionSource<string?> Message { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Report(ProgressNotificationValue value) => Message.TrySetResult(value.Message);
    }

    private static IEnumerable<string> NamesIn(string table) => table.Split('\n').Skip(1).Select(line => line.Split(' ')[0]);

    // Windows can take some milliseconds to show a change to another process.
    private static async Task<IEnumerable<string>> NamesWhenAsync(McpClient client, int count)
    {
        for (var look = 0; ; look++)
        {
            var names = NamesIn(await CallAsync(client, "list_connections")).ToList();
            if (names.Count == count || look == 20)
            {
                return names;
            }

            await Task.Delay(50, Token);
        }
    }

    private async Task<string> SnapshotAsync() => string.Join(
        '\n',
        (await _store.ReadProfileAsync(_companyA, null, Token))
            .Select(e => $"{e.Target}={Encoding.UTF8.GetString(e.Content.Span)}")
            .Order(StringComparer.Ordinal));
}
