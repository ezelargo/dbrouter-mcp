using System.Diagnostics.CodeAnalysis;

namespace DbRouter.Core.Connections;

/// <summary>A database engine known to DB Router.</summary>
public sealed record Engine
{
    public static readonly Engine SqlServer = new("sqlserver");

    private Engine(string id) => Id = id;

    public string Id { get; }

    public static bool TryParse(string? id, [NotNullWhen(true)] out Engine? engine)
    {
        engine = id == SqlServer.Id ? SqlServer : null;
        return engine is not null;
    }

    public override string ToString() => Id;
}
