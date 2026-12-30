using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using DbRouter.Cli.Commands;

namespace DbRouter.Cli.Mcp.Management;

/// <summary>
/// Opens the confirmation window and waits for its outcome, one window at a time. They talk through
/// a pipe that only the current user can open.
/// </summary>
/// <param name="open">Starts the window for a pipe name.</param>
/// <param name="patience">How long a call waits; the window can stay open for longer.</param>
public sealed class ConfirmationWindow(Action<string> open, TimeSpan patience) : IDisposable
{
    // Codex gives up on a tool after 60 seconds.
    private static readonly TimeSpan DefaultPatience = TimeSpan.FromSeconds(45);

    private static readonly TimeSpan OpeningLimit = TimeSpan.FromSeconds(15);

    private readonly SemaphoreSlim _turn = new(1);

    public ConfirmationWindow()
        : this(OpenConsole, DefaultPatience)
    {
    }

    public async Task<ChangeOutcome> AskAsync(ChangeRequest request, CancellationToken cancellationToken)
    {
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        waiting.CancelAfter(patience);
        try
        {
            await _turn.WaitAsync(waiting.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ChangeOutcome(ChangeResult.Busy);
        }

        var session = new CancellationTokenSource();
        var running = RunAsync(request, session);
        try
        {
            return await running.WaitAsync(waiting.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ChangeOutcome(ChangeResult.StillOpen);
        }
        catch (OperationCanceledException)
        {
            // The agent took the call back: closing the pipe closes the window.
            try
            {
                await session.CancelAsync();
            }
            catch (ObjectDisposedException)
            {
                // It had just finished.
            }

            throw;
        }
    }

    public void Dispose() => _turn.Dispose();

    /// <summary>Never throws. It outlives the call when the developer takes long.</summary>
    private async Task<ChangeOutcome> RunAsync(ChangeRequest request, CancellationTokenSource session)
    {
        try
        {
            var name = $"dbrouter-{Guid.NewGuid():N}";
            await using var pipe = new NamedPipeServerStream(
                name,
                PipeDirection.InOut,
                maxNumberOfServerInstances: 1,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            using (var opening = CancellationTokenSource.CreateLinkedTokenSource(session.Token))
            {
                opening.CancelAfter(OpeningLimit);
                try
                {
                    open(name);
                    await pipe.WaitForConnectionAsync(opening.Token);
                }
                catch (Exception error) when (error is Win32Exception or InvalidOperationException or OperationCanceledException)
                {
                    return new ChangeOutcome(ChangeResult.NoWindow);
                }
            }

            // The window closes by itself first; this only covers one that hangs.
            session.CancelAfter(TimeSpan.FromSeconds(request.DeadlineSeconds + 15));
            await pipe.WriteAsync(Encoding.UTF8.GetBytes(request.ToJson() + "\n"), session.Token);
            using var reader = new StreamReader(pipe, leaveOpen: true);
            return ChangeOutcome.Parse(await reader.ReadLineAsync(session.Token));
        }
        catch (Exception error) when (error is IOException or OperationCanceledException)
        {
            return new ChangeOutcome(ChangeResult.Closed);
        }
        finally
        {
            session.Dispose();
            _turn.Release();
        }
    }

    // Through the shell, so that Windows gives it a console of its own.
    private static void OpenConsole(string pipeName)
    {
        using var process = Process.Start(
            new ProcessStartInfo(Environment.ProcessPath!, [WindowCommand.CommandName, pipeName])
            {
                UseShellExecute = true, WorkingDirectory = AppContext.BaseDirectory,
            });
    }
}
