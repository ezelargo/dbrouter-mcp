namespace DbRouter.Core.Queries;

public enum QueryErrorKind
{
    UnknownConnection,
    UnavailableConnection,
    EmptySql,
    ReadOnlyRefused,
    Unreachable,
    LoginFailed,
    Timeout,
    StoreError,
    DatabaseError,
    Internal,
}

/// <summary>
/// A failure the agent is told about. Whoever creates it makes sure the message holds no secret;
/// no inner exception is kept, so nothing else can reach a log.
/// </summary>
public sealed class QueryException(QueryErrorKind kind, string message) : Exception(message)
{
    public QueryErrorKind Kind { get; } = kind;
}
