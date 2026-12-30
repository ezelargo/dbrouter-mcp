using System.CommandLine;
using DbRouter.Cli.Console;
using DbRouter.Core.Connections;
using DbRouter.Core.Names;

namespace DbRouter.Cli.Commands;

/// <summary><c>dbrouter connections add</c>.</summary>
internal static class ConnectionsAddCommand
{
    private sealed record Request(
        Name Name, Name Profile, Name? Tenant, Name Environment, Engine Engine, bool Writable, bool Replace, bool Yes);

    public static Command Build(CliServices services)
    {
        var name = CommonOptions.ConnectionName();
        var profile = CommonOptions.Profile();
        var tenant = CommonOptions.Tenant("Client the connection belongs to. Leave out for shared databases.");
        var environment = CommonOptions.Environment();
        var engine = new Option<Engine>("--engine")
        {
            Description = "Database engine: sqlserver.",
            DefaultValueFactory = _ => Engine.SqlServer,
            CustomParser = result =>
            {
                if (!Engine.TryParse(result.Tokens[0].Value, out var parsed))
                {
                    result.AddError($"Not a known engine. Use {Engine.SqlServer}.");
                }

                return parsed;
            },
        };
        var writable = new Option<bool>("--writable")
        {
            Description = "Allow changes. Without it the connection is read-only.",
            Arity = ArgumentArity.Zero,
        };
        var replace = new Option<bool>("--replace")
        {
            Description = "Replace the connection if it exists.",
            Arity = ArgumentArity.Zero,
        };
        var yes = CommonOptions.Yes();

        var command = new Command("add", "Store a connection. The connection string is asked for and never shown.")
        {
            name, profile, tenant, environment, engine, writable, replace, yes, CommonOptions.WindowsStoreOnly(),
        };
        command.SetAction((result, cancellationToken) => RunAsync(
            services,
            new Request(
                result.GetRequiredValue(name),
                result.GetRequiredValue(profile),
                result.GetValue(tenant),
                result.GetRequiredValue(environment),
                result.GetRequiredValue(engine),
                result.GetValue(writable),
                result.GetValue(replace),
                result.GetValue(yes)),
            cancellationToken));
        return command;
    }

    private static async Task<int> RunAsync(CliServices services, Request request, CancellationToken cancellationToken)
    {
        var console = services.Console;
        if (!StoreAccess.IsAvailable(services))
        {
            return ExitCodes.Failed;
        }

        if (!console.IsInteractive)
        {
            console.Error.WriteLine("The connection string must be typed or pasted in a terminal; input is redirected.");
            return ExitCodes.InvalidUsage;
        }

        var place = await ConnectionChanges.FindAsync(services, request.Profile, request.Name, cancellationToken);
        if (place.Existing is not null)
        {
            if (!request.Replace)
            {
                console.Error.WriteLine(
                    $"Connection '{place.Name}' already exists in profile '{place.Profile}'. Use --replace to replace it.");
                return ExitCodes.Failed;
            }

            console.Error.WriteLine(
                $"Connection '{place.Name}' in profile '{place.Profile}' ({place.Current}) will be replaced.");
            if (Confirmation.Ask(console, "Replace?", request.Yes) is { } exitCode)
            {
                return exitCode;
            }
        }

        if (HiddenPrompt.Ask(console, "Connection string:") is not { } connectionString)
        {
            console.Error.WriteLine("Cancelled. Nothing was changed.");
            return ExitCodes.Cancelled;
        }

        var definition = new ConnectionDefinition
        {
            Engine = request.Engine,
            Tenant = request.Tenant,
            Environment = request.Environment,
            ReadOnly = !request.Writable,
            ConnectionString = connectionString,
        };
        if (!ConnectionChanges.TrySerialize(services, definition, out var content, out var reason))
        {
            console.Error.WriteLine(reason);
            return ExitCodes.Failed;
        }

        await services.Store.WriteAsync(place.Profile, place.Name, content, cancellationToken);
        console.Out.WriteLine($"Saved connection '{place.Name}' in profile '{place.Profile}' ({definition}).");
        return ExitCodes.Success;
    }
}
