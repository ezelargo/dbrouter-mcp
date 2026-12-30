using System.CommandLine;
using DbRouter.Cli.Output;
using DbRouter.Core.Connections;
using DbRouter.Core.Names;

namespace DbRouter.Cli.Commands;

/// <summary><c>dbrouter connections list</c>.</summary>
internal static class ConnectionsListCommand
{
    private const string None = "-";

    public static Command Build(CliServices services)
    {
        var profile = CommonOptions.Profile();
        var tenant = CommonOptions.Tenant("Show only this client's connections.");
        var details = new Option<bool>("--details")
        {
            Description = "Also show the server and database names.",
            Arity = ArgumentArity.Zero,
        };

        var command = new Command("list", "List the connections of a profile. Never shows secrets.")
        {
            profile, tenant, details,
        };
        command.SetAction((result, cancellationToken) => RunAsync(
            services,
            result.GetRequiredValue(profile),
            result.GetValue(tenant),
            result.GetValue(details),
            cancellationToken));
        return command;
    }

    private static async Task<int> RunAsync(
        CliServices services, Name profile, Name? tenant, bool details, CancellationToken cancellationToken)
    {
        if (!StoreAccess.IsAvailable(services))
        {
            return ExitCodes.Failed;
        }

        var entries = await StoreAccess.ReadProfileAsync(services, profile, cancellationToken);
        if (entries.Count == 0)
        {
            await StoreAccess.ReportUnknownProfileAsync(services, profile, cancellationToken);
            return ExitCodes.Failed;
        }

        if (tenant is not null)
        {
            entries = [.. entries.Where(e => tenant.Equals(e.Definition?.Tenant))];
            if (entries.Count == 0)
            {
                services.Console.Out.WriteLine($"No connections for tenant '{tenant}' in profile '{profile}'.");
                return ExitCodes.Success;
            }
        }

        string[] detailHeaders = details ? ["SERVER", "DATABASE"] : [];
        TableWriter.Write(
            services.Console.Out,
            ["NAME", "TENANT", "ENGINE", "ENV", "ACCESS", .. detailHeaders, "STATUS"],
            entries.Select(e => Row(e, details)));
        return ExitCodes.Success;
    }

    private static string[] Row(StoredConnection entry, bool details)
    {
        var definition = entry.Definition;
        string[] detailCells = details
            ? [entry.ServerTarget?.Server ?? None, entry.ServerTarget is { Database.Length: > 0 } t ? t.Database : None]
            : [];
        return
        [
            entry.Target.ConnectionText,
            definition?.Tenant?.Value ?? None,
            definition?.Engine.Id ?? None,
            definition?.Environment.Value ?? None,
            definition is null ? None : definition.ReadOnly ? "read-only" : "read-write",
            .. detailCells,
            entry.IsValid ? "ok" : $"invalid: {entry.InvalidReason}",
        ];
    }
}
