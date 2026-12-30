using DbRouter.Cli.Console;
using DbRouter.Core.Connections;
using DbRouter.Core.Engines;
using DbRouter.Core.Stores;

namespace DbRouter.Cli;

/// <summary>Everything a command needs from outside. Tests replace each part.</summary>
public sealed class CliServices
{
    public required IConsole Console { get; init; }

    public required IConnectionStore Store { get; init; }

    public required IReadOnlyList<IEngineValidator> Validators { get; init; }

    /// <summary>Whether the operating system has the Windows store.</summary>
    public required bool IsWindows { get; init; }

    public EntryReader EntryReader => new(Store.Namespace, Validators);
}
