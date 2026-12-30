using System.CommandLine;
using DbRouter.Cli.Console;
using DbRouter.Core.Names;

namespace DbRouter.Cli.Commands;

/// <summary><c>dbrouter connections remove</c>.</summary>
internal static class ConnectionsRemoveCommand
{
    public static Command Build(CliServices services)
    {
        var name = CommonOptions.ConnectionName();
        var profile = CommonOptions.Profile();
        var yes = CommonOptions.Yes();

        var command = new Command("remove", "Remove one connection.") { name, profile, yes, CommonOptions.WindowsStoreOnly() };
        command.SetAction((result, cancellationToken) => RunAsync(
            services,
            result.GetRequiredValue(name),
            result.GetRequiredValue(profile),
            result.GetValue(yes),
            cancellationToken));
        return command;
    }

    private static async Task<int> RunAsync(
        CliServices services, Name name, Name profile, bool yes, CancellationToken cancellationToken)
    {
        if (!StoreAccess.IsAvailable(services))
        {
            return ExitCodes.Failed;
        }

        var console = services.Console;
        var place = await ConnectionChanges.FindAsync(services, profile, name, cancellationToken);
        if (place.Entries.Count == 0)
        {
            await StoreAccess.ReportUnknownProfileAsync(services, profile, cancellationToken);
            return ExitCodes.Failed;
        }

        if (place.Existing is not { } entry)
        {
            console.Error.WriteLine($"Connection '{name}' does not exist in profile '{place.Profile}'.");
            console.Error.WriteLine($"Existing connections: {StoreAccess.Names(place.Entries)}");
            return ExitCodes.Failed;
        }

        console.Error.WriteLine($"To remove: '{place.Name}' in profile '{place.Profile}'.");
        if (Confirmation.Ask(console, "Remove 1 connection?", yes) is { } exitCode)
        {
            return exitCode;
        }

        await services.Store.DeleteAsync(entry.Target.Text, cancellationToken);
        console.Out.WriteLine($"Removed connection '{place.Name}' from profile '{place.Profile}'.");
        return ExitCodes.Success;
    }
}
