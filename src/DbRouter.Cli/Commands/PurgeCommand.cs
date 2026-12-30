using System.CommandLine;
using DbRouter.Cli.Console;
using DbRouter.Cli.Output;

namespace DbRouter.Cli.Commands;

/// <summary><c>dbrouter purge</c>.</summary>
internal static class PurgeCommand
{
    public static Command Build(CliServices services)
    {
        var yes = CommonOptions.Yes();
        var command = new Command("purge", "Remove everything DB Router stored on this machine.") { yes, CommonOptions.WindowsStoreOnly() };
        command.SetAction((result, cancellationToken) => RunAsync(services, result.GetValue(yes), cancellationToken));
        return command;
    }

    private static async Task<int> RunAsync(CliServices services, bool yes, CancellationToken cancellationToken)
    {
        if (!StoreAccess.IsAvailable(services))
        {
            return ExitCodes.Failed;
        }

        var console = services.Console;
        var entries = await StoreAccess.ReadAllAsync(services, cancellationToken);
        if (entries.Count == 0)
        {
            console.Out.WriteLine(ProfilesListCommand.NoEntries);
            return ExitCodes.Success;
        }

        console.Error.WriteLine("To remove:");
        foreach (var entry in entries)
        {
            console.Error.WriteLine($"  {TableWriter.Clean(entry.Target.Text)}");
        }

        var count = StoreAccess.Count(entries.Count, "DB Router entry", "DB Router entries");
        if (Confirmation.Ask(console, $"Remove all {count}?", yes) is { } exitCode)
        {
            return exitCode;
        }

        await StoreAccess.DeleteAsync(services, entries, cancellationToken);
        console.Out.WriteLine($"Removed {count}.");
        return ExitCodes.Success;
    }
}
