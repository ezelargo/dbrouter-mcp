using DbRouter.Core.Names;

namespace DbRouter.Core.Connections;

/// <summary>What one stored connection holds. Only <see cref="ConnectionString"/> is secret.</summary>
/// <remarks>A class and not a record, so no generated member ever prints the connection string.</remarks>
public sealed class ConnectionDefinition
{
    public const int CurrentFormatVersion = 1;

    public required Engine Engine { get; init; }

    public Name? Tenant { get; init; }

    public required Name Environment { get; init; }

    public bool ReadOnly { get; init; } = true;

    /// <summary>Secret. Never print, log or put in an error message.</summary>
    public required string ConnectionString { get; init; }

    public override string ToString() =>
        $"{(Tenant is null ? "no tenant" : $"tenant {Tenant}")}, {Engine}, {Environment}, {(ReadOnly ? "read-only" : "read-write")}";
}
