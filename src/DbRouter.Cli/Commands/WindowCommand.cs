using System.CommandLine;
using System.IO.Pipes;
using DbRouter.Cli.Console;
using DbRouter.Cli.Mcp.Management;
using DbRouter.Core.Connections;
using DbRouter.Core.Stores;

namespace DbRouter.Cli.Commands;

/// <summary>
/// The hidden <c>dbrouter confirm-window</c>, which the server starts in a console window of its
/// own. It shows a change, asks for the connection string and the confirmation, and makes the
/// change itself, so that the server only learns the outcome.
/// </summary>
internal static class WindowCommand
{
    public const string CommandName = "confirm-window";

    private static readonly TimeSpan ResultShownFor = TimeSpan.FromSeconds(2);

    public static Command Build(CliServices services)
    {
        var pipe = new Argument<string>("pipe") { Description = "Where the server is waiting." };
        var command = new Command(CommandName, "Used by the server to ask the developer to confirm a change.")
        {
            pipe,
        };
        command.Hidden = true;
        command.SetAction((result, cancellationToken) => StoreAccess.IsAvailable(services)
            ? RunAsync(services, result.GetRequiredValue(pipe), ResultShownFor, cancellationToken)
            : Task.FromResult(ExitCodes.Failed));
        return command;
    }

    public static async Task<int> RunAsync(
        CliServices services, string pipeName, TimeSpan resultShownFor, CancellationToken cancellationToken)
    {
        await using var pipe = new NamedPipeClientStream(
            ".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            await pipe.ConnectAsync(TimeSpan.FromSeconds(10), cancellationToken);
            using var reader = new StreamReader(pipe, leaveOpen: true);
            if (!ChangeRequest.TryParse(await reader.ReadLineAsync(cancellationToken), out var request))
            {
                return ExitCodes.Failed;
            }

            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(request.DeadlineSeconds));
            using var serverGone = new CancellationTokenSource();
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken, deadline.Token, serverGone.Token);
            _ = WatchAsync(reader, serverGone);

            ChangeOutcome outcome;
            try
            {
                outcome = await AskAsync(services, request, stop.Token);
            }
            catch (OperationCanceledException) when (deadline.IsCancellationRequested)
            {
                outcome = new ChangeOutcome(ChangeResult.Expired);
            }

            await pipe.WriteAsync(System.Text.Encoding.UTF8.GetBytes(outcome.ToJson() + "\n"), cancellationToken);
            services.Console.Error.WriteLine();
            services.Console.Error.WriteLine(outcome.Result switch
            {
                ChangeResult.Saved => "Saved.",
                ChangeResult.Removed => "Removed.",
                ChangeResult.Refused => outcome.Detail,
                ChangeResult.Expired => "Time is up. Nothing was changed.",
                _ => "Cancelled. Nothing was changed.",
            });
            await Task.Delay(resultShownFor, cancellationToken);
            return outcome.Result is ChangeResult.Saved or ChangeResult.Removed ? ExitCodes.Success : ExitCodes.Cancelled;
        }
        catch (Exception error) when (error is IOException or TimeoutException or UnauthorizedAccessException)
        {
            // The server went away: there is nobody to answer to.
            return ExitCodes.Failed;
        }
    }

    // The server sends nothing after the request, so the end of a read means that it is gone.
    private static async Task WatchAsync(StreamReader reader, CancellationTokenSource serverGone)
    {
        try
        {
            await reader.ReadLineAsync(CancellationToken.None);
            await serverGone.CancelAsync();
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException)
        {
            try
            {
                await serverGone.CancelAsync();
            }
            catch (ObjectDisposedException)
            {
                // The window already finished.
            }
        }
    }

    private static async Task<ChangeOutcome> AskAsync(
        CliServices services, ChangeRequest request, CancellationToken cancellationToken)
    {
        if (!services.Console.IsInteractive)
        {
            return Refused("The confirmation window has no keyboard input.");
        }

        var console = new WaitingConsole(services.Console, cancellationToken);
        try
        {
            var place = await ConnectionChanges.FindAsync(services, request.Profile, request.Connection, cancellationToken);
            if (Problem(request, place) is { } problem)
            {
                return Refused(problem);
            }

            Show(console, request, place);
            console.DiscardPendingKeys();
            return request.Action == ChangeAction.Remove
                ? await RemoveAsync(services, console, request, cancellationToken)
                : await SaveAsync(services, console, request, cancellationToken);
        }
        catch (StoreException error)
        {
            return Refused(error.Message);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // Only the type: the message of an unknown error could hold a secret.
            return Refused($"Unexpected error ({error.GetType().Name}).");
        }
    }

    private static async Task<ChangeOutcome> SaveAsync(
        CliServices services, IConsole console, ChangeRequest request, CancellationToken cancellationToken)
    {
        ConnectionDefinition definition;
        ReadOnlyMemory<byte> content;
        while (true)
        {
            if (HiddenPrompt.Ask(console, "Connection string (not shown; Ctrl+C cancels):") is not { } connectionString)
            {
                return new ChangeOutcome(ChangeResult.Cancelled);
            }

            definition = new ConnectionDefinition
            {
                Engine = Engine.SqlServer,
                Tenant = request.Tenant,
                Environment = request.Environment!,
                ReadOnly = !request.Writable,
                ConnectionString = connectionString,
            };
            if (ConnectionChanges.TrySerialize(services, definition, out content, out var reason))
            {
                break;
            }

            console.Error.WriteLine($"{reason} Try again.");
        }

        if ((request.Writable || request.Action == ChangeAction.Replace) && !SaysYes(console, "save"))
        {
            return new ChangeOutcome(ChangeResult.Cancelled);
        }

        // Things may have changed while the window was open. From here on the change is made.
        var place = await ConnectionChanges.FindAsync(services, request.Profile, request.Connection, cancellationToken);
        if (Problem(request, place) is { } problem)
        {
            return Refused(problem);
        }

        cancellationToken.ThrowIfCancellationRequested();
        await services.Store.WriteAsync(place.Profile, place.Name, content, CancellationToken.None);
        return new ChangeOutcome(ChangeResult.Saved, definition.ToString());
    }

    private static async Task<ChangeOutcome> RemoveAsync(
        CliServices services, IConsole console, ChangeRequest request, CancellationToken cancellationToken)
    {
        if (!SaysYes(console, "remove"))
        {
            return new ChangeOutcome(ChangeResult.Cancelled);
        }

        var place = await ConnectionChanges.FindAsync(services, request.Profile, request.Connection, cancellationToken);
        if (Problem(request, place) is { } problem)
        {
            return Refused(problem);
        }

        cancellationToken.ThrowIfCancellationRequested();
        await services.Store.DeleteAsync(place.Existing!.Target.Text, CancellationToken.None);
        return new ChangeOutcome(ChangeResult.Removed);
    }

    private static string? Problem(ChangeRequest request, ConnectionChanges.Place place) =>
        (request.Action, place.Existing) switch
        {
            (ChangeAction.Add, not null) => $"Connection '{place.Name}' already exists.",
            (ChangeAction.Replace or ChangeAction.Remove, null) => $"Connection '{place.Name}' does not exist any more.",
            _ => null,
        };

    private static void Show(IConsole console, ChangeRequest request, ConnectionChanges.Place place)
    {
        var action = request.Action switch
        {
            ChangeAction.Add => "add a connection",
            ChangeAction.Replace => "REPLACE a connection",
            _ => "REMOVE a connection",
        };
        console.Error.WriteLine($"DB Router - {action}");
        console.Error.WriteLine();
        Line("Profile", place.Profile.Value);
        Line("Connection", place.Name.Value);
        if (place.Current is { } current)
        {
            Line("Now", current);
        }

        if (request.Action != ChangeAction.Remove)
        {
            Line("Tenant", request.Tenant?.Value ?? "none");
            Line("Environment", request.Environment!.Value);
            Line("Access", request.Writable ? "READ-WRITE: the agent will be able to change data" : "read-only");
        }

        console.Error.WriteLine();

        void Line(string label, string value) => console.Error.WriteLine($"  {label,-12} {value}");
    }

    // The whole word, so that keys meant for another program cannot confirm.
    private static bool SaysYes(IConsole console, string action)
    {
        console.Error.Write($"Type yes to {action} it: ");
        var answer = LineReader.Read(console, echo: true, echoLimit: 3);
        return string.Equals(answer?.Trim(), "yes", StringComparison.OrdinalIgnoreCase);
    }

    private static ChangeOutcome Refused(string reason) => new(ChangeResult.Refused, reason);

    /// <summary>A console whose wait for a key ends when the window has to close.</summary>
    private sealed class WaitingConsole(IConsole inner, CancellationToken stop) : IConsole
    {
        private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(15);

        public TextWriter Out => inner.Out;

        public TextWriter Error => inner.Error;

        public bool IsInteractive => inner.IsInteractive;

        public bool KeyAvailable => inner.KeyAvailable;

        public void DiscardPendingKeys() => inner.DiscardPendingKeys();

        public IDisposable CaptureControlC() => inner.CaptureControlC();

        public ConsoleKeyInfo ReadKey()
        {
            while (!inner.KeyAvailable)
            {
                stop.WaitHandle.WaitOne(Pause);
                stop.ThrowIfCancellationRequested();
            }

            return inner.ReadKey();
        }
    }
}
