using DbRouter.Core.Engines;
using DbRouter.Core.Connections;
using DbRouter.Core.Names;

namespace DbRouter.Core.Routing;

/// <summary>A connection ready to be used by a provider.</summary>
public sealed class RoutedConnection
{
    public required Name Profile { get; init; }

    public required Name Name { get; init; }

    public required Engine Engine { get; init; }

    /// <summary>The effective value: forced by the instance, or the connection's own.</summary>
    public required bool ReadOnly { get; init; }

    /// <summary>Secret. Never print, log or put in an error message.</summary>
    public required string ConnectionString { get; init; }

    public override string ToString() => $"{Profile}/{Name}";
}
