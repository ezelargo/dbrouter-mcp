using DbRouter.Core.Engines;
using DbRouter.Core.Names;

namespace DbRouter.Core.Connections;

/// <summary>
/// A stored entry after checking it. It is valid when <see cref="InvalidReason"/> is null; then the
/// name, definition and server target are all present.
/// </summary>
public sealed class StoredConnection
{
    public required TargetName Target { get; init; }

    public ConnectionDefinition? Definition { get; init; }

    public ConnectionTarget? ServerTarget { get; init; }

    public string? InvalidReason { get; init; }

    public Name? Name => Target.Connection;

    public bool IsValid => InvalidReason is null;

    /// <summary>The entry does not even belong to a profile.</summary>
    public bool IsMalformed => Target.Profile is null;

    public override string ToString() => Target.Text;
}
