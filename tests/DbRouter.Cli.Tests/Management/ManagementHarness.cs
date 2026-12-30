using DbRouter.Cli.Commands;
using DbRouter.Cli.Mcp;
using DbRouter.Cli.Mcp.Management;
using DbRouter.Core.Names;
using DbRouter.Core.Queries;
using DbRouter.Providers.SqlServer;
using DbRouter.TestSupport;
using ModelContextProtocol.Protocol;

namespace DbRouter.Cli.Tests.Management;

/// <summary>
/// The management tools with a real pipe. The window runs in this process, over a scripted console.
/// </summary>
internal sealed class ManagementHarness : IDisposable
{
    private readonly StringWriter _log = new() { NewLine = "\n" };
    private readonly ConfirmationWindow _window;
    private readonly ToolCallPipeline _pipeline;

    public ManagementHarness(string? environment = null, TimeSpan? patience = null, Action<string>? open = null)
    {
        _window = new ConfirmationWindow(open ?? Open, patience ?? TimeSpan.FromSeconds(20));
        _pipeline = new ToolCallPipeline(new QueryOptions { TimeoutSeconds = 1 }, _log, TimeProvider.System);
        Tools = new ManagementTools(
            Services(new FakeConsole()),
            new ServerSettings
            {
                Profile = Name.Create("companyA"),
                Environment = environment is null ? null : Name.Create(environment),
                Manage = true,
            },
            _window,
            _pipeline);
    }

    public ManagementTools Tools { get; }

    public InMemoryConnectionStore Store { get; } = new();

    public string Log => _log.ToString();

    /// <summary>The console of the next window to open.</summary>
    public FakeConsole Console { get; set; } = new();

    public int Opened { get; private set; }

    /// <summary>The last window; ends with its exit code.</summary>
    public Task<int> Window { get; private set; } = Task.FromResult(0);

    public string Content(string name) => Store.ContentOf($"DBRouter:companyA:{name}");

    public void Given(string name, string environment = "dev") => Store.AddRaw(
        $"DBRouter:companyA:{name}",
        $$"""{"formatVersion":1,"engine":"sqlserver","environment":"{{environment}}","connectionString":"{{CliHarness.Secret}}"}""");

    public Task<string> AddAsync(
        string name, string environment = "dev", string? tenant = null, bool writable = false, bool replace = false, bool fails = false) =>
        TextAsync(Tools.AddConnection(name, environment, tenant, writable, replace, TestContext.Current.CancellationToken), fails);

    public Task<string> RemoveAsync(string name, bool fails = false) =>
        TextAsync(Tools.RemoveConnection(name, TestContext.Current.CancellationToken), fails);

    public void Dispose()
    {
        _pipeline.Dispose();
        _window.Dispose();
    }

    private void Open(string pipe)
    {
        Opened++;
        var services = Services(Console);
        Window = Task.Run(() => WindowCommand.RunAsync(services, pipe, TimeSpan.Zero, CancellationToken.None));
    }

    private CliServices Services(FakeConsole console) => new()
    {
        Console = console,
        Store = Store,
        Validators = [new SqlServerConnectionStringValidator()],
        IsWindows = true,
    };

    private async Task<string> TextAsync(Task<CallToolResult> call, bool fails)
    {
        var result = await call;
        var text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        Assert.True(fails == (result.IsError ?? false), text);
        Assert.DoesNotContain("sentinel", text + Log + Console.ErrorText + Console.OutText, StringComparison.OrdinalIgnoreCase);
        return text;
    }
}
