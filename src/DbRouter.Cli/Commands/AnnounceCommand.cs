using System.CommandLine;
using System.Text.Json;
using DbRouter.Cli.Mcp;

namespace DbRouter.Cli.Commands;

/// <summary>
/// <c>dbrouter announce</c>: a hook that Claude Code and Codex run before a tool call, to leave its
/// connection in the terminal. The progress message of the server goes away when the call ends.
/// </summary>
/// <remarks>It must never end with exit code 2, which would stop the call that it only announces.</remarks>
internal static class AnnounceCommand
{
    public const string Name = "announce";

    private const string Claude = "claude";
    private const string Codex = "codex";

    public static Command Build(CliServices services)
    {
        var agent = new Option<string>("--agent")
        {
            Description = "The agent that runs the hook: claude or codex.",
            DefaultValueFactory = _ => Claude,
        };
        agent.AcceptOnlyFromAmong(Claude, Codex);
        var command = new Command(
            Name, "Hook for Claude Code and Codex: show the connection of each tool call (reads the call from standard input).")
        {
            agent,
        };
        command.SetAction((result, cancellationToken) =>
            RunAsync(services, result.GetValue(agent) == Codex, cancellationToken));
        return command;
    }

    private static async Task<int> RunAsync(CliServices services, bool isCodex, CancellationToken cancellationToken)
    {
        if (services.Console.IsInteractive)
        {
            services.Console.Error.WriteLine("This command is a hook: the agent runs it. See the README to set it up.");
            return ExitCodes.Failed;
        }

        await using var input = services.OpenInput();
        if (await ReadCallAsync(input, cancellationToken) is { } call)
        {
            var arguments = isCodex
                ? services.AgentFiles.CodexArguments(call.Server, call.Folder)
                : services.AgentFiles.ClaudeArguments(call.Server, call.Folder);
            if (CallNotice.FromArguments(arguments).Text(call.Connection, call.Sql) is { } text)
            {
                // Escaped to plain ASCII, so the encoding of the terminal does not matter.
                services.Console.Out.WriteLine(JsonSerializer.Serialize(new { systemMessage = text }));
            }
        }

        return ExitCodes.Success;
    }

    private static async Task<Call?> ReadCallAsync(Stream input, CancellationToken cancellationToken)
    {
        try
        {
            using var call = await JsonDocument.ParseAsync(input, cancellationToken: cancellationToken);
            return call.RootElement.ValueKind == JsonValueKind.Object
                && call.RootElement.TryGetProperty("tool_input", out var arguments)
                && arguments.ValueKind == JsonValueKind.Object
                && Text(arguments, "connection") is { } connection
                    ? new Call(ServerOf(Text(call.RootElement, "tool_name")), Text(call.RootElement, "cwd"), connection, Text(arguments, "sql"))
                    : null;
        }
        catch (Exception error) when (error is JsonException or IOException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The server in <c>mcp__server__tool</c>.</summary>
    private static string ServerOf(string? tool)
    {
        const string Prefix = "mcp__";
        var end = tool?.LastIndexOf("__", StringComparison.Ordinal) ?? -1;
        return end > Prefix.Length && tool!.StartsWith(Prefix, StringComparison.Ordinal) ? tool[Prefix.Length..end] : "";
    }

    private static string? Text(JsonElement parent, string property) =>
        parent.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private sealed record Call(string Server, string? Folder, string Connection, string? Sql);
}
