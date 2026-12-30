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

        var command = new Command("remove", "Remove one connection.") { name, profile, yes };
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
        var entries = await StoreAccess.ReadProfileAsync(services, profile, cancellationToken);
        if (entries.Count == 0)
        {
            await StoreAccess.ReportUnknownProfileAsync(services, profile, cancellationToken);
            return ExitCodes.Failed;
        }

        var entry = entries.FirstOrDefault(e => name.Equals(e.Name));
        if (entry is null)
        {
            console.Error.WriteLine($"Connection '{name}' does not exist in profile '{entries[0].Target.Profile}'.");
            console.Error.WriteLine($"Existing connections: {StoreAccess.Names(entries)}");
            return ExitCodes.Failed;
        }

        console.Error.WriteLine($"To remove: '{entry.Name}' in profile '{entry.Target.Profile}'.");
        if (Confirmation.Ask(console, "Remove 1 connection?", yes) is { } exitCode)
        {
            return exitCode;
        }

        await services.Store.DeleteAsync(entry.Target.Text, cancellationToken);
        console.Out.WriteLine($"Removed connection '{entry.Name}' from profile '{entry.Target.Profile}'.");
        return ExitCodes.Success;
    }
}
