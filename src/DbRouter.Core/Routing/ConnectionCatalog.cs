using DbRouter.Core.Connections;
using DbRouter.Core.Engines;
using DbRouter.Core.Names;
using DbRouter.Core.Queries;
using DbRouter.Core.Stores;

namespace DbRouter.Core.Routing;

/// <summary>What the agent may know about a connection. Never holds the connection string.</summary>
/// <param name="Name">As stored; may hold any character when the entry is not valid.</param>
/// <param name="ReadOnly">The effective value; null when the entry is not valid.</param>
/// <param name="UnavailableReason">Null when the connection can be used.</param>
public sealed record ConnectionView(
    string Name, Name? Tenant, Engine? Engine, Name? Environment, bool? ReadOnly, string? UnavailableReason);

/// <summary>
/// The connections one server instance serves. The store is read again on every call, so changes
/// are seen without a restart.
/// </summary>
public sealed class ConnectionCatalog(
    IConnectionSource source,
    IReadOnlyList<IEngineValidator> validators,
    Name profile,
    Name? environment,
    bool readOnlyInstance)
{
    private readonly EntryReader _reader = new(source.Namespace, validators);

    public Name Profile => profile;

    public async Task<IReadOnlyList<ConnectionView>> ListAsync(CancellationToken cancellationToken) =>
    [
        .. (await ReadAsync(cancellationToken)).Select(e => new ConnectionView(
            e.Target.ConnectionText,
            e.Definition?.Tenant,
            e.Definition?.Engine,
            e.Definition?.Environment,
            e.Definition is null ? null : IsReadOnly(e.Definition),
            e.InvalidReason)),
    ];

    /// <summary>Finds a connection by name, or fails with a message that helps to pick another.</summary>
    public async Task<RoutedConnection> GetAsync(string? name, CancellationToken cancellationToken)
    {
        var entries = await ReadAsync(cancellationToken);
        if (entries.Count == 0)
        {
            throw new QueryException(QueryErrorKind.UnknownConnection, EmptyHint);
        }

        var isName = Name.TryCreate(name, out var wanted);
        var entry = isName ? entries.FirstOrDefault(e => wanted!.Equals(e.Name)) : null;
        if (entry is null)
        {
            // A text that is not a name is not repeated: it could be a connection string.
            var problem = isName ? $"Connection '{wanted}' does not exist here." : "That is not a connection name.";
            var valid = string.Join(", ", entries.Where(e => e.IsValid).Select(e => e.Name));
            throw new QueryException(
                QueryErrorKind.UnknownConnection, $"{problem} Valid names: {(valid.Length == 0 ? "none" : valid)}");
        }

        if (entry.Definition is not { } definition)
        {
            throw new QueryException(
                QueryErrorKind.UnavailableConnection,
                $"Connection '{entry.Name}' is not available: {entry.InvalidReason}");
        }

        return new RoutedConnection
        {
            Profile = entry.Target.Profile!,
            Name = entry.Name!,
            Engine = definition.Engine,
            ReadOnly = IsReadOnly(definition),
            ConnectionString = definition.ConnectionString,
        };
    }

    /// <summary>
    /// After a login failure, reads the connection again from a source that keeps a copy.
    /// </summary>
    /// <returns>The connection, if its connection string is now another one; otherwise null.</returns>
    public async Task<RoutedConnection?> RefreshAsync(RoutedConnection failed, CancellationToken cancellationToken)
    {
        if (source is not IRefreshableSource refreshable)
        {
            return null;
        }

        refreshable.Invalidate();
        try
        {
            var current = await GetAsync(failed.Name.Value, cancellationToken);
            return current.ConnectionString == failed.ConnectionString ? null : current;
        }
        catch (QueryException)
        {
            // The login failure is what the agent has to know; the next call reports this one.
            return null;
        }
    }

    public string EmptyHint =>
        $"No connections in profile '{profile}'{(environment is null ? "" : $" for environment '{environment}'")}. "
        + (source is IConnectionStore ? AddHint : "They are managed outside DB Router.");

    private string AddHint =>
        $"Add one with: dbrouter connections add <name> --profile {profile} --env {environment?.Value ?? "<env>"}";

    private bool IsReadOnly(ConnectionDefinition definition) => readOnlyInstance || definition.ReadOnly;

    private async Task<List<StoredConnection>> ReadAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<RawEntry> entries;
        try
        {
            entries = await source.ReadProfileAsync(profile, environment, cancellationToken);
        }
        catch (StoreException error)
        {
            throw new QueryException(QueryErrorKind.StoreError, error.Message);
        }

        // The environment of an entry that cannot be read is unknown. It stays listed, with its
        // reason, so the developer can find it; it can never be used.
        return
        [
            .. entries
                .Select(_reader.Read)
                .Where(e => environment is null || e.Definition is null || environment.Equals(e.Definition.Environment))
                .OrderBy(e => e.Target.Text, StringComparer.OrdinalIgnoreCase),
        ];
    }
}
