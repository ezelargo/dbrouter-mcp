using DbRouter.Core.Names;

namespace DbRouter.Core.Stores;

/// <summary>A source that the command line can also change.</summary>
public interface IConnectionStore : IConnectionSource
{
    /// <summary>Largest content, in bytes, that one entry can hold.</summary>
    int MaxContentBytes { get; }

    /// <summary>Every entry in the namespace, malformed ones included.</summary>
    Task<IReadOnlyList<RawEntry>> EnumerateAllAsync(CancellationToken cancellationToken);

    /// <summary>Creates the entry, or overwrites it if it exists.</summary>
    Task WriteAsync(Name profile, Name connection, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);

    /// <summary>Deletes by exact target, so malformed entries can go too. False if it did not exist.</summary>
    Task<bool> DeleteAsync(string target, CancellationToken cancellationToken);
}
