using DbRouter.Core.Connections;
using DbRouter.Core.Queries;
using DbRouter.Core.Routing;

namespace DbRouter.Core.Providers;

/// <summary>Runs queries on one database engine.</summary>
/// <remarks>Failures are thrown as <see cref="QueryException"/>, whose message holds no secret.</remarks>
public interface IDatabaseProvider
{
    Engine Engine { get; }

    /// <summary>Whether the request is certain not to change anything. Never contacts the database.</summary>
    ReadOnlyCheck CheckReadOnly(string sql);

    /// <summary>
    /// Runs the request. On a read-only connection the provider itself refuses what
    /// <see cref="CheckReadOnly"/> does not allow, and runs the rest so that no change can be kept.
    /// </summary>
    Task<QueryResult> ExecuteAsync(
        RoutedConnection connection, string sql, QueryOptions options, CancellationToken cancellationToken);

    /// <summary>Always runs as on a read-only connection.</summary>
    Task<QueryResult> ListSchemasAsync(
        RoutedConnection connection, QueryOptions options, CancellationToken cancellationToken);

    /// <summary>Always runs as on a read-only connection.</summary>
    /// <param name="schema">Only this schema; null for all.</param>
    Task<QueryResult> ListTablesAsync(
        RoutedConnection connection, string? schema, QueryOptions options, CancellationToken cancellationToken);
}

/// <summary>Result of the read-only check.</summary>
/// <param name="Reason">What was refused; null when allowed.</param>
public sealed record ReadOnlyCheck(string? Reason)
{
    public static readonly ReadOnlyCheck Ok = new((string?)null);

    public bool Allowed => Reason is null;
}
