using DbRouter.Cli.Mcp;
using DbRouter.Core.Stores;
using DbRouter.Providers.SqlServer;
using DbRouter.Stores.AwsSecretsManager;
using DbRouter.TestSupport;

namespace DbRouter.Cli.Tests;

/// <summary>Runs whole command lines against the fakes.</summary>
internal sealed class CliHarness
{
    public const string Secret = "Server=example-host;Database=clientA;User Id=sentinel-user;Password=sentinel-pass";

    public FakeConsole Console { get; private set; } = new();

    public InMemoryConnectionStore Store { get; } = new();

    public bool IsWindows { get; set; } = true;

    public Func<AwsStoreOptions, IConnectionSource>? AwsSource { get; set; }

    /// <summary>What a command that reads standard input finds there.</summary>
    public string Input { get; init; } = "";

    public AgentFiles AgentFiles { get; init; } = new("missing", "missing");

    /// <summary>What <c>serve</c> was asked to run; the server itself is not started.</summary>
    public ServerSettings? Served { get; private set; }

    /// <summary>Runs one command with a fresh console, prepared by <paramref name="script"/>.</summary>
    public Task<int> RunAsync(string[] args, Action<FakeConsole>? script = null)
    {
        Console = new FakeConsole();
        script?.Invoke(Console);
        return CliApp.RunAsync(
            new CliServices
            {
                Console = Console,
                Store = Store,
                Validators = [new SqlServerConnectionStringValidator()],
                IsWindows = IsWindows,
                OpenInput = () => new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Input)),
                AgentFiles = AgentFiles,
                AwsSource = options => AwsSource?.Invoke(options) ?? throw new InvalidOperationException("No AWS in this test."),
                Serve = (_, settings, _) =>
                {
                    Served = settings;
                    return Task.FromResult(ExitCodes.Success);
                },
            },
            args,
            TestContext.Current.CancellationToken);
    }

    /// <summary>Stores connections through the real command.</summary>
    public async Task GivenAsync(string profile, params string[] names)
    {
        foreach (var name in names)
        {
            Assert.Equal(
                ExitCodes.Success,
                await RunAsync($"connections add {name} --profile {profile} --env dev", c => c.Answer(Secret)));
        }
    }

    public Task<int> RunAsync(string commandLine, Action<FakeConsole>? script = null) =>
        RunAsync(commandLine.Split(' ', StringSplitOptions.RemoveEmptyEntries), script);
}
