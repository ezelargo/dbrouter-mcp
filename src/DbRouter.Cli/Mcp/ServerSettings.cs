using DbRouter.Core.Names;
using DbRouter.Core.Queries;

namespace DbRouter.Cli.Mcp;

/// <summary>What one server instance serves. Holds nothing secret.</summary>
public sealed record ServerSettings
{
    public required Name Profile { get; init; }

    /// <summary>Serve only this environment; null for all.</summary>
    public Name? Environment { get; init; }

    /// <summary>Makes every connection read-only, whatever its own flag says.</summary>
    public bool ReadOnly { get; init; }

    public QueryOptions Query { get; init; } = new();
}
