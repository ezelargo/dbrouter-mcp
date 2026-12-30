using System.ComponentModel;
using DbRouter.Cli.Commands;
using DbRouter.Core.Names;
using DbRouter.Core.Stores;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace DbRouter.Cli.Mcp.Management;

/// <summary>
/// Changes to the stored connections, offered only with <c>--manage</c>. The agent proposes; the
/// developer decides in a window that the agent cannot answer.
/// </summary>
[McpServerToolType]
public sealed class ManagementTools(
    CliServices services, ServerSettings settings, ConfirmationWindow window, ToolCallPipeline pipeline)
{
    [McpServerTool(Name = "add_connection", ReadOnly = false, Destructive = true, OpenWorld = false)]
    [Description(
        "Add a database connection, or replace one. A window opens on the developer's computer: they type the connection "
        + "string there and confirm. Never ask for the connection string or a password, and tell the developer to look for "
        + "the window.")]
    public Task<CallToolResult> AddConnection(
        [Description("Connection name: 1 to 64 letters, digits, '_' or '-', for example clientA_dev.")] string name,
        [Description("Environment, for example dev, test or prod. Follow the ones list_connections shows.")] string environment,
        [Description("Client the connection belongs to. Leave out for shared databases.")] string? tenant = null,
        [Description("Allow changing data. Only if the developer asked for it; otherwise it is read-only.")] bool writable = false,
        [Description("Replace the connection if it exists. Every value is replaced, so give them all.")] bool replace = false,
        CancellationToken cancellationToken = default) =>
        pipeline.RunAsync(
            "add_connection",
            name,
            null,
            token => AddAsync(name, environment, tenant, writable, replace, token),
            cancellationToken,
            waitsForDeveloper: true);

    [McpServerTool(Name = "remove_connection", ReadOnly = false, Destructive = true, OpenWorld = false)]
    [Description(
        "Remove a stored database connection; the database itself is not touched. A window opens on the developer's "
        + "computer, where they confirm: tell them to look for it.")]
    public Task<CallToolResult> RemoveConnection(
        [Description("Connection name.")] string name,
        CancellationToken cancellationToken = default) =>
        pipeline.RunAsync(
            "remove_connection", name, null, token => RemoveAsync(name, token), cancellationToken, waitsForDeveloper: true);

    private async Task<ToolOutput> AddAsync(
        string name, string environment, string? tenant, bool writable, bool replace, CancellationToken cancellationToken)
    {
        // What is not a name is not repeated: it could be a secret passed by mistake.
        if (!Name.TryCreate(name, out var connection))
        {
            return Refused($"Not a valid connection name. {Name.Rules}");
        }

        if (!Name.TryCreate(environment, out var env))
        {
            return Refused($"Not a valid environment. {Name.Rules}");
        }

        Name? client = null;
        if (!string.IsNullOrEmpty(tenant) && !Name.TryCreate(tenant, out client))
        {
            return Refused($"Not a valid tenant. {Name.Rules}");
        }

        return await WithStoreAsync(async () =>
        {
            var place = await ConnectionChanges.FindAsync(services, settings.Profile, connection, cancellationToken);
            if (place.Existing is not null && !replace)
            {
                return Refused($"Connection '{place.Name}' already exists. Set replace to true to replace it.");
            }

            var replaces = place.Existing is not null;
            var outcome = await window.AskAsync(
                new ChangeRequest
                {
                    Action = replaces ? ChangeAction.Replace : ChangeAction.Add,
                    Profile = place.Profile,
                    Connection = place.Name,
                    Tenant = client,
                    Environment = env,
                    Writable = writable,
                    DeadlineSeconds = settings.ConfirmTimeoutSeconds,
                },
                cancellationToken);
            var command = $"dbrouter connections add {place.Name} --profile {place.Profile} --env {env}"
                + (client is null ? "" : $" --tenant {client}")
                + (writable ? " --writable" : "")
                + (replaces ? " --replace" : "");
            var elsewhere = settings.Environment is null || settings.Environment.Equals(env)
                ? ""
                : $" This server only serves the environment '{settings.Environment}', so it does not list this connection.";
            return Describe(outcome, $"Saved connection '{place.Name}' ({outcome.Detail}).{elsewhere}", command, elsewhere);
        });
    }

    private async Task<ToolOutput> RemoveAsync(string name, CancellationToken cancellationToken)
    {
        if (!Name.TryCreate(name, out var connection))
        {
            return Refused($"Not a valid connection name. {Name.Rules}");
        }

        return await WithStoreAsync(async () =>
        {
            var place = await ConnectionChanges.FindAsync(services, settings.Profile, connection, cancellationToken);
            if (place.Existing is null)
            {
                return Refused(
                    $"Connection '{connection}' does not exist. Existing connections: "
                    + (place.Entries.Count == 0 ? "none" : StoreAccess.Names(place.Entries)));
            }

            var outcome = await window.AskAsync(
                new ChangeRequest
                {
                    Action = ChangeAction.Remove,
                    Profile = place.Profile,
                    Connection = place.Name,
                    DeadlineSeconds = settings.ConfirmTimeoutSeconds,
                },
                cancellationToken);
            return Describe(
                outcome,
                $"Removed connection '{place.Name}'.",
                $"dbrouter connections remove {place.Name} --profile {place.Profile}",
                "");
        });
    }

    private static async Task<ToolOutput> WithStoreAsync(Func<Task<ToolOutput>> action)
    {
        try
        {
            return await action();
        }
        catch (StoreException error)
        {
            return Refused(error.Message);
        }
    }

    private static ToolOutput Describe(ChangeOutcome outcome, string done, string command, string note)
    {
        var (text, isError) = outcome.Result switch
        {
            ChangeResult.Saved or ChangeResult.Removed => (done, false),
            ChangeResult.Cancelled => ("The developer cancelled. Nothing was changed.", true),
            ChangeResult.Expired => ("The developer did not answer in time. Nothing was changed.", true),
            ChangeResult.StillOpen => (
                "The window is still open on the developer's computer. Do not ask again."
                + (note.Length > 0 ? note : " When they finish, list_connections will show the change."),
                false),
            ChangeResult.Busy => ("Another confirmation window is open. Try again when the developer finishes.", true),
            ChangeResult.NoWindow => ($"The window could not be opened. Ask the developer to run: {command}", true),
            ChangeResult.Refused => ($"{outcome.Detail} Nothing was changed.", true),
            _ => ("The window was closed. Check with list_connections whether anything changed.", true),
        };
        return new ToolOutput(text, 0) { IsError = isError, Outcome = outcome.Result.ToString() };
    }

    private static ToolOutput Refused(string reason) =>
        new(reason, 0) { IsError = true, Outcome = nameof(ChangeResult.Refused) };
}
