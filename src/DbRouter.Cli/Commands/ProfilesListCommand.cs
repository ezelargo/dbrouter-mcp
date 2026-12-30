using System.CommandLine;
using System.Globalization;
using DbRouter.Cli.Output;

namespace DbRouter.Cli.Commands;

/// <summary><c>dbrouter profiles list</c>.</summary>
internal static class ProfilesListCommand
{
    public const string NoEntries = "No DB Router entries found.";

    public static Command Build(CliServices services)
    {
        var command = new Command("list", "List every profile and its number of connections.")
        {
            CommonOptions.WindowsStoreOnly(),
        };
        command.SetAction((_, cancellationToken) => RunAsync(services, cancellationToken));
        return command;
    }

    private static async Task<int> RunAsync(CliServices services, CancellationToken cancellationToken)
    {
        if (!StoreAccess.IsAvailable(services))
        {
            return ExitCodes.Failed;
        }

        var entries = await StoreAccess.ReadAllAsync(services, cancellationToken);
        if (entries.Count == 0)
        {
            services.Console.Out.WriteLine(NoEntries);
            return ExitCodes.Success;
        }

        // Malformed entries belong to no profile and go last.
        var groups = entries
            .GroupBy(e => e.Target.Profile)
            .OrderBy(g => g.Key is null)
            .ThenBy(g => g.Key?.Value, StringComparer.OrdinalIgnoreCase);
        TableWriter.Write(
            services.Console.Out,
            ["PROFILE", "CONNECTIONS", "INVALID"],
            groups.Select(g => (string[])
            [
                g.Key?.Value ?? "(malformed)",
                g.Count().ToString(CultureInfo.InvariantCulture),
                g.Count(e => !e.IsValid).ToString(CultureInfo.InvariantCulture),
            ]));
        return ExitCodes.Success;
    }
}
