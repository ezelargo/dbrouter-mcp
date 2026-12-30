using System.CommandLine;
using DbRouter.Cli.Console;
using DbRouter.Core.Names;

namespace DbRouter.Cli.Commands;

/// <summary><c>dbrouter profiles remove</c>.</summary>
internal static class ProfilesRemoveCommand
{
    public static Command Build(CliServices services)
    {
        var profile = CommonOptions.ProfileArgument();
        var yes = CommonOptions.Yes();

        var command = new Command("remove", "Remove a profile and all its connections.") { profile, yes, CommonOptions.WindowsStoreOnly() };
        command.SetAction((result, cancellationToken) => RunAsync(
            services, result.GetRequiredValue(profile), result.GetValue(yes), cancellationToken));
        return command;
    }

    private static async Task<int> RunAsync(
        CliServices services, Name profile, bool yes, CancellationToken cancellationToken)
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

        var name = entries[0].Target.Profile;
        var connections = StoreAccess.Count(entries.Count, "connection");
        console.Error.WriteLine($"To remove from profile '{name}': {StoreAccess.Names(entries)}");
        if (Confirmation.Ask(console, $"Remove profile '{name}' and its {connections}?", yes) is { } exitCode)
        {
            return exitCode;
        }

        await StoreAccess.DeleteAsync(services, entries, cancellationToken);
        console.Out.WriteLine($"Removed profile '{name}' and its {connections}.");
        return ExitCodes.Success;
    }
}
