using System.CommandLine;
using DbRouter.Cli.Output;
using DbRouter.Core.Connections;
using DbRouter.Core.Names;
using DbRouter.Stores.AwsSecretsManager;

namespace DbRouter.Cli.Commands;

/// <summary><c>dbrouter connections list</c>.</summary>
internal static class ConnectionsListCommand
{
    private const string None = "-";

    public static Command Build(CliServices services)
    {
        var profile = CommonOptions.Profile();
        var store = new StoreOptions(required: false, withRefresh: false);
        var environment = CommonOptions.EnvironmentFilter();
        var tenant = CommonOptions.Tenant("Show only this client's connections.");
        var details = new Option<bool>("--details")
        {
            Description = "Also show the server and database names.",
            Arity = ArgumentArity.Zero,
        };

        var command = new Command("list", "List the connections of a profile. Never shows secrets.")
        {
            profile, environment, tenant, details, store.Store,
        };
        store.AddAwsOptionsTo(command);
        command.SetAction((result, cancellationToken) => RunAsync(
            services,
            store.ReadAws(result),
            result.GetRequiredValue(profile),
            result.GetValue(environment),
            result.GetValue(tenant),
            result.GetValue(details),
            cancellationToken));
        return command;
    }

    private static async Task<int> RunAsync(
        CliServices services,
        AwsStoreOptions? aws,
        Name profile,
        Name? environment,
        Name? tenant,
        bool details,
        CancellationToken cancellationToken)
    {
        if (aws is null && !StoreAccess.IsAvailable(services))
        {
            return ExitCodes.Failed;
        }

        var entries = await StoreAccess.ReadProfileAsync(
            services, services.SourceFor(aws), profile, environment, cancellationToken);
        if (entries.Count == 0)
        {
            if (aws is not null)
            {
                services.Console.Error.WriteLine($"Profile '{profile}' has no connections in AWS.");
                return ExitCodes.Failed;
            }

            await StoreAccess.ReportUnknownProfileAsync(services, profile, cancellationToken);
            return ExitCodes.Failed;
        }

        if (environment is not null)
        {
            // The environment of an entry that cannot be read is unknown, so it stays.
            entries = [.. entries.Where(e => e.Definition is null || environment.Equals(e.Definition.Environment))];
            if (entries.Count == 0)
            {
                services.Console.Out.WriteLine($"No connections for environment '{environment}' in profile '{profile}'.");
                return ExitCodes.Success;
            }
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
