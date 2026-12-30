using DbRouter.Core.Connections;
using DbRouter.Core.Queries;

namespace DbRouter.Core.Providers;

/// <summary>Finds the provider of an engine.</summary>
public sealed class ProviderRegistry(IEnumerable<IDatabaseProvider> providers)
{
    private readonly Dictionary<Engine, IDatabaseProvider> _providers = providers.ToDictionary(p => p.Engine);

    public IDatabaseProvider For(Engine engine) =>
        _providers.TryGetValue(engine, out var provider)
            ? provider
            : throw new QueryException(QueryErrorKind.Internal, $"Engine '{engine}' is not supported.");
}
