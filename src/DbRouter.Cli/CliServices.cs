using DbRouter.Cli.Console;
using DbRouter.Cli.Mcp;
using DbRouter.Core.Connections;
using DbRouter.Core.Engines;
using DbRouter.Core.Providers;
using DbRouter.Core.Stores;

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

    /// <summary>Whether the operating system has the Windows store.</summary>
    public required bool IsWindows { get; init; }

    public EntryReader EntryReader => new(Store.Namespace, Validators);
}
