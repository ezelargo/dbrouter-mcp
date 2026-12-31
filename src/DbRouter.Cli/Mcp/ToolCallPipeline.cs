using System.Diagnostics;
using System.Globalization;
using DbRouter.Cli.Output;
using DbRouter.Core.Queries;
using ModelContextProtocol.Protocol;

namespace DbRouter.Cli.Mcp;

/// <summary>Text for the agent and the number of rows for the log.</summary>
public sealed record ToolOutput(string Text, int Rows)
{
    public bool IsError { get; init; }

    /// <summary>How the call ended, for the log.</summary>
    public string Outcome { get; init; } = "ok";
}

/// <summary>
/// Every tool call goes through here: it waits for its turn, is bounded by the timeout, turns
/// failures into safe messages and leaves one line in the log.
/// </summary>
public sealed class ToolCallPipeline(QueryOptions options, TextWriter log, TimeProvider time) : IDisposable
{
    private readonly SemaphoreSlim _turns = new(options.MaxConcurrency);
    private readonly TextWriter _log = TextWriter.Synchronized(log);

    /// <param name="connection">As the agent wrote it; null for tools that take none.</param>
    /// <param name="sql">Only logged when the settings say so.</param>
    /// <param name="waitsForDeveloper">
    /// The call bounds its own waiting: it takes no turn, so queries go on, and has no timeout.
    /// </param>
    public async Task<CallToolResult> RunAsync(
        string tool,
        string? connection,
        string? sql,
        Func<CancellationToken, Task<ToolOutput>> action,
        CancellationToken cancellationToken,
        bool waitsForDeveloper = false)
    {
        var started = time.GetTimestamp();
        using var timeout = new CancellationTokenSource(
            waitsForDeveloper ? Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(options.TimeoutSeconds), time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        var rows = 0;
        var outcome = "ok";
        try
        {
            ToolOutput output;
            if (waitsForDeveloper)
            {
                output = await action(linked.Token);
            }
            else
            {
                await _turns.WaitAsync(linked.Token);
                try
                {
                    output = await action(linked.Token);
                }
                finally
                {
                    _turns.Release();
                }
            }

            rows = output.Rows;
            outcome = output.Outcome;
            return Result(output.Text, output.IsError);
        }
        catch (QueryException error)
        {
            outcome = error.Kind.ToString();
            return Result(error.Message, isError: true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            outcome = "Cancelled";
            throw;
        }
        catch (OperationCanceledException error) when (timeout.IsCancellationRequested)
        {
            outcome = nameof(QueryErrorKind.Timeout);
            return Result(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The request did not finish in {options.TimeoutSeconds} seconds and was cancelled.")
                    + (error is QueryStoppedException ? " " + QueryStoppedException.Hint : ""),
                isError: true);
        }
        catch (Exception error)
        {
            // Only the type: the message of an unknown error could hold a secret.
            outcome = $"{nameof(QueryErrorKind.Internal)} ({error.GetType().Name})";
            return Result($"Internal error ({error.GetType().Name}).", isError: true);
        }
        finally
        {
            Log(tool, connection, sql, time.GetElapsedTime(started), rows, outcome);
        }
    }

    public void Dispose() => _turns.Dispose();

    private static CallToolResult Result(string text, bool isError) =>
        new() { Content = [new TextContentBlock { Text = text }], IsError = isError };

    private void Log(string tool, string? connection, string? sql, TimeSpan duration, int rows, string outcome)
    {
        var line = string.Create(
            CultureInfo.InvariantCulture,
            $"{time.GetUtcNow():yyyy-MM-ddTHH:mm:ss.fffZ} {tool} connection={SafeName(connection)} duration={duration.TotalMilliseconds:F0}ms rows={rows} outcome={outcome}");

        // On one line, so a request cannot forge log lines.
        _log.WriteLine(options.LogSql && sql is not null ? $"{line} sql={TableWriter.Clean(sql)}" : line);
    }

    // What is not a name could be a connection string passed by mistake.
    private static string SafeName(string? connection) =>
        connection is null ? "-" : Core.Names.Name.TryCreate(connection, out var name) ? name.Value : "(not a name)";
}
