using System.CommandLine;
using System.Text.Json;
using DbRouter.Core.Names;

namespace DbRouter.Cli.Commands;

/// <summary>
/// <c>dbrouter announce</c>: a hook that Claude Code and Codex run before a tool call, to show its
/// connection in the terminal. They only show the name of the MCP server, which is the same for
/// every client.
/// </summary>
/// <remarks>It never fails: a non-zero exit code could stop the call that it only announces.</remarks>
internal static class AnnounceCommand
{
    public static Command Build(CliServices services)
    {
        var command = new Command(
            "announce", "Hook for Claude Code and Codex: show the connection of each tool call (reads the call from standard input).");
        command.SetAction((_, cancellationToken) => RunAsync(services, cancellationToken));
        return command;
    }

    private static async Task<int> RunAsync(CliServices services, CancellationToken cancellationToken)
    {
        if (services.Console.IsInteractive)
        {
            services.Console.Error.WriteLine("This command is a hook: the agent runs it. See the README to set it up.");
            return ExitCodes.InvalidUsage;
        }

        await using var input = services.OpenInput();
        if (await ReadConnectionAsync(input, cancellationToken) is { } connection)
        {
            // Escaped to plain ASCII, so the encoding of the terminal does not matter.
            services.Console.Out.WriteLine(JsonSerializer.Serialize(new { systemMessage = $"▶ {connection}" }));
        }

        return ExitCodes.Success;
    }

    /// <summary>Null if the call has no connection, or something that is not a name, which could be a secret.</summary>
    private static async Task<Name?> ReadConnectionAsync(Stream input, CancellationToken cancellationToken)
    {
        try
        {
            using var call = await JsonDocument.ParseAsync(input, cancellationToken: cancellationToken);
            return call.RootElement.ValueKind == JsonValueKind.Object
                && call.RootElement.TryGetProperty("tool_input", out var arguments)
                && arguments.ValueKind == JsonValueKind.Object
                && arguments.TryGetProperty("connection", out var connection)
                && connection.ValueKind == JsonValueKind.String
                && Name.TryCreate(connection.GetString(), out var name)
                    ? name
                    : null;
        }
        catch (Exception error) when (error is JsonException or IOException or InvalidOperationException)
        {
            return null;
        }
    }
}
