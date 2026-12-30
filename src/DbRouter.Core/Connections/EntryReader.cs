using DbRouter.Core.Engines;
using DbRouter.Core.Stores;

namespace DbRouter.Core.Connections;

/// <summary>Turns stored entries into valid connections, or invalid ones with a safe reason.</summary>
public sealed class EntryReader(string @namespace, IEnumerable<IEngineValidator> validators)
{
    private readonly Dictionary<Engine, IEngineValidator> _validators = validators.ToDictionary(v => v.Engine);

    public StoredConnection Read(RawEntry entry)
    {
        var target = TargetName.Parse(@namespace, entry.Target);
        if (entry.Problem is { } problem)
        {
            return Invalid(problem);
        }

        if (target.Profile is null)
        {
            return Invalid("not a valid entry name");
        }

        if (target.Connection is null)
        {
            return Invalid("not a valid connection name");
        }

        if (!DefinitionSerializer.TryDeserialize(entry.Content.Span, out var definition, out var reason))
        {
            return Invalid(reason);
        }

        if (!_validators.TryGetValue(definition.Engine, out var validator))
        {
            return Invalid("unknown engine");
        }

        return validator.TryValidate(definition.ConnectionString, out var serverTarget, out reason)
            ? new StoredConnection { Target = target, Definition = definition, ServerTarget = serverTarget }
            : Invalid(reason);

        StoredConnection Invalid(string why) => new() { Target = target, InvalidReason = why };
    }
}
