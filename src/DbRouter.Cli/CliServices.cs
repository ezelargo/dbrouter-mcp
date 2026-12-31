using DbRouter.Cli.Console;
using DbRouter.Cli.Mcp;
using DbRouter.Core.Connections;
using DbRouter.Core.Engines;
using DbRouter.Core.Providers;
using DbRouter.Core.Stores;
using DbRouter.Stores.AwsSecretsManager;

namespace DbRouter.Cli;

/// <summary>Everything a command needs from outside. Tests replace each part.</summary>
public sealed class CliServices
{
    public required IConsole Console { get; init; }

    public required IConnectionStore Store { get; init; }

    public required IReadOnlyList<IEngineValidator> Validators { get; init; }

    /// <summary>What runs queries; only the server needs it.</summary>
    public IReadOnlyList<IDatabaseProvider> Providers { get; init; } = [];

    /// <summary>Runs the MCP server until the agent closes it.</summary>
    public Func<CliServices, ServerSettings, CancellationToken, Task<int>> Serve { get; init; } = McpServerHost.RunAsync;

    /// <summary>Opens standard input for the command that reads it whole.</summary>
    public Func<Stream> OpenInput { get; init; } = System.Console.OpenStandardInput;

    /// <summary>Where the agents keep the arguments of each server.</summary>
    public AgentFiles AgentFiles { get; init; } = AgentFiles.Default();

    /// <summary>Whether the operating system has the Windows store.</summary>
    public required bool IsWindows { get; init; }

    /// <summary>Opens the AWS source; AWS is not contacted until something is read.</summary>
    public Func<AwsStoreOptions, IConnectionSource> AwsSource { get; init; } = options => new AwsSecretsSource(options);

    /// <param name="aws">Null for the Windows store.</param>
    public IConnectionSource SourceFor(AwsStoreOptions? aws) => aws is null ? Store : AwsSource(aws);

    public EntryReader EntryReader => new(Store.Namespace, Validators);
}
