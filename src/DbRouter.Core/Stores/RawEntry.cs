namespace DbRouter.Core.Stores;

/// <summary>One stored entry as found, before checking it. <see cref="Content"/> is secret.</summary>
/// <param name="problem">Why the source already knows it cannot be used; safe to show. Null if it does not.</param>
public sealed class RawEntry(string target, ReadOnlyMemory<byte> content, string? problem = null)
{
    public string? Problem { get; } = problem;

    public string Target { get; } = target;

    public ReadOnlyMemory<byte> Content { get; } = content;

    public override string ToString() => Target;
}
