namespace DbRouter.Core.Stores;

/// <summary>One stored entry as found, before checking it. <see cref="Content"/> is secret.</summary>
public sealed class RawEntry(string target, ReadOnlyMemory<byte> content)
{
    public string Target { get; } = target;

    public ReadOnlyMemory<byte> Content { get; } = content;

    public override string ToString() => Target;
}
