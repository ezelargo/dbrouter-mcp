using DbRouter.Core.Names;
using DbRouter.Core.Queries;
using DbRouter.Stores.AwsSecretsManager;

namespace DbRouter.Cli.Mcp;

/// <summary>What one server instance serves. Holds nothing secret.</summary>
public sealed record ServerSettings
{
    public static readonly Limit ConfirmTimeoutLimit = new(300, 30, 3_600);

    /// <summary>Where the connections are, when it is AWS; null for the Windows store.</summary>
    public AwsStoreOptions? Aws { get; init; }

    public required Name Profile { get; init; }

    /// <summary>Serve only this environment; null for all.</summary>
    public Name? Environment { get; init; }

    /// <summary>Makes every connection read-only, whatever its own flag says.</summary>
    public bool ReadOnly { get; init; }

    /// <summary>Offers the tools that change the stored connections.</summary>
    public bool Manage { get; init; }

    /// <summary>Seconds a confirmation window waits for the developer.</summary>
    public int ConfirmTimeoutSeconds { get; init; } = ConfirmTimeoutLimit.Default;

    /// <summary>What the terminal shows while a call runs.</summary>
    public CallNotice Notice { get; init; } = new();

    public QueryOptions Query { get; init; } = new();
}
