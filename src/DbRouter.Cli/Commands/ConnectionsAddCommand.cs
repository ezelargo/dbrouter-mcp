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
            name, profile, tenant, environment, engine, writable, replace, yes,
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

        // An existing profile or connection keeps the casing it was created with.
        var entries = await StoreAccess.ReadProfileAsync(services, request.Profile, cancellationToken);
        var profile = entries.Count > 0 ? entries[0].Target.Profile! : request.Profile;
        var existing = entries.FirstOrDefault(e => request.Name.Equals(e.Name));
        var name = existing?.Name ?? request.Name;

        if (existing is not null)
        {
            if (!request.Replace)
            {
                console.Error.WriteLine(
                    $"Connection '{name}' already exists in profile '{profile}'. Use --replace to replace it.");
                return ExitCodes.Failed;
            }

            var current = existing.Definition?.ToString() ?? $"invalid: {existing.InvalidReason}";
            console.Error.WriteLine($"Connection '{name}' in profile '{profile}' ({current}) will be replaced.");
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

        var validator = services.Validators.First(v => v.Engine == request.Engine);
        if (!validator.TryValidate(connectionString, out _, out var reason))
        {
            console.Error.WriteLine(reason);
            return ExitCodes.Failed;
        }

        var definition = new ConnectionDefinition
        {
            Engine = request.Engine,
            Tenant = request.Tenant,
            Environment = request.Environment,
            ReadOnly = !request.Writable,
            ConnectionString = connectionString,
        };
        if (!DefinitionSerializer.TrySerialize(definition, services.Store.MaxContentBytes, out var content))
        {
            console.Error.WriteLine("The connection string is too long to be stored.");
            return ExitCodes.Failed;
        }

        await services.Store.WriteAsync(profile, name, content, cancellationToken);
        console.Out.WriteLine($"Saved connection '{name}' in profile '{profile}' ({definition}).");
        return ExitCodes.Success;
    }
}
