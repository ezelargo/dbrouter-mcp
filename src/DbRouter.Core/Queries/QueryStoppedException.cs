namespace DbRouter.Core.Queries;

/// <summary>
/// The call was cancelled while the database was running the query, so the connection works. Any
/// other cancellation (waiting for a turn, connecting) is a plain <see cref="OperationCanceledException"/>.
/// </summary>
public sealed class QueryStoppedException(CancellationToken token)
    : OperationCanceledException("The query was stopped while it was running.", token)
{
    /// <summary>For the agent, when the reason was the time limit.</summary>
    public const string Hint =
        "The connection works: the query was still running. Do not repeat it as it is; write a lighter one "
        + "(fewer rows, smaller steps, no LIKE '%...%' in a join). If it changes data, check first what was applied.";
}
