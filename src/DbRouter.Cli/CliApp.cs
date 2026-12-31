using System.CommandLine;
using System.CommandLine.Parsing;
using DbRouter.Cli.Commands;
using DbRouter.Core.Stores;

namespace DbRouter.Cli;

/// <summary>The <c>dbrouter</c> command line.</summary>
public static class CliApp
{
    public const string NotWindows = "Windows Credential Manager is only available on Windows.";

    public static RootCommand Build(CliServices services) =>
        new("Gives an AI agent access to many databases from one MCP server.")
        {
            new Command("connections", "Manage stored connections.")
            {
                ConnectionsAddCommand.Build(services),
                ConnectionsListCommand.Build(services),
                ConnectionsRemoveCommand.Build(services),
            },
            new Command("profiles", "Manage groups of connections.")
            {
                ProfilesListCommand.Build(services),
                ProfilesRemoveCommand.Build(services),
            },
            PurgeCommand.Build(services),
            ServeCommand.Build(services),
            AnnounceCommand.Build(services),
            WindowCommand.Build(services),
        };

    public static async Task<int> RunAsync(
        CliServices services, string[] args, CancellationToken cancellationToken = default)
    {
        var console = services.Console;

        // Response files are off: an argument starting with '@' must not read a file.
        var result = Build(services).Parse(args, new ParserConfiguration { ResponseFileTokenReplacer = null });
        if (result.Errors.Count > 0)
        {
            foreach (var message in result.Errors.Select(e => SafeMessage(result, e)).Distinct())
            {
                console.Error.WriteLine(message);
            }

            console.Error.WriteLine("Use --help to see the options.");

            // For the agents, exit code 2 of a hook means that the call must not run.
            return result.CommandResult.Command.Name == AnnounceCommand.Name ? ExitCodes.Failed : ExitCodes.InvalidUsage;
        }

        try
        {
            return await result.InvokeAsync(
                new InvocationConfiguration
                {
                    Output = console.Out,
                    Error = console.Error,
                    EnableDefaultExceptionHandler = false,
                },
                cancellationToken);
        }
        catch (StoreException error)
        {
            console.Error.WriteLine(error.Message);
            return ExitCodes.Failed;
        }
        catch (OperationCanceledException)
        {
            console.Error.WriteLine("Cancelled.");
            return ExitCodes.Cancelled;
        }
        catch (Exception error)
        {
            // Only the type: the message of an unknown error could hold a secret.
            console.Error.WriteLine($"Unexpected error ({error.GetType().Name}).");
            return ExitCodes.Failed;
        }
    }

    /// <summary>
    /// The parser quotes what it could not understand, and that could be a connection string typed
    /// in the wrong place, so any message quoting a value is replaced.
    /// </summary>
    private static string SafeMessage(ParseResult result, ParseError error)
    {
        var values = result.Tokens
            .Where(t => t.Type == TokenType.Argument)
            .Select(t => t.Value)
            .Concat(result.UnmatchedTokens);
        return values.Any(v => error.Message.Contains($"'{v}'", StringComparison.Ordinal))
            ? "Unknown command or unexpected value (not shown, in case it is a secret)."
            : error.Message;
    }
}
