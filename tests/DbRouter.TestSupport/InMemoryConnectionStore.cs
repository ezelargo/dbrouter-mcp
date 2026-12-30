using System.Text;
using DbRouter.Core.Connections;
using DbRouter.Core.Names;
using DbRouter.Core.Stores;

namespace DbRouter.TestSupport;

/// <summary>Behaves like the Windows store, without touching the operating system.</summary>
public sealed class InMemoryConnectionStore : IConnectionStore
{
    private readonly Dictionary<string, RawEntry> _entries = new(StringComparer.OrdinalIgnoreCase);

    public string Namespace => TargetName.DefaultNamespace;

    public int MaxContentBytes => 2560;

    /// <summary>When set, every call fails with this message.</summary>
    public string? Failure { get; set; }

    public IEnumerable<string> Targets => _entries.Values.Select(e => e.Target);

    /// <summary>Puts an entry in as another program could, valid or not.</summary>
    public void AddRaw(string target, string content) =>
        _entries[target] = new RawEntry(target, Encoding.UTF8.GetBytes(content));

    public string ContentOf(string target) => Encoding.UTF8.GetString(_entries[target].Content.Span);

    public Task<IReadOnlyList<RawEntry>> ReadProfileAsync(
        Name profile, Name? environment, CancellationToken cancellationToken) =>
        Find(TargetName.Prefix(Namespace, profile));

    public Task<IReadOnlyList<RawEntry>> EnumerateAllAsync(CancellationToken cancellationToken) =>
        Find(TargetName.Prefix(Namespace));

    public Task WriteAsync(
        Name profile, Name connection, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        ThrowIfFailing();
        var target = TargetName.Format(Namespace, profile, connection);
        target = _entries.TryGetValue(target, out var existing) ? existing.Target : target;
        _entries[target] = new RawEntry(target, content.ToArray());
        return Task.CompletedTask;
    }

    public Task<bool> DeleteAsync(string target, CancellationToken cancellationToken)
    {
        ThrowIfFailing();
        return Task.FromResult(_entries.Remove(target));
    }

    private Task<IReadOnlyList<RawEntry>> Find(string prefix)
    {
        ThrowIfFailing();
        return Task.FromResult<IReadOnlyList<RawEntry>>(
            [.. _entries.Values.Where(e => e.Target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))]);
    }

    private void ThrowIfFailing()
    {
        if (Failure is not null)
        {
            throw new StoreException(Failure);
        }
    }
}
