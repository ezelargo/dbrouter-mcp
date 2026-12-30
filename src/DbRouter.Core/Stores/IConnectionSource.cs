using DbRouter.Core.Names;

namespace DbRouter.Core.Stores;

/// <summary>Where connections are read from. Failures are thrown as <see cref="StoreException"/>.</summary>
public interface IConnectionSource
{
    /// <summary>First part of every target name in this source.</summary>
    string Namespace { get; }

    /// <summary>
    /// Entries of a profile (ignoring case). <paramref name="environment"/> only lets a source read
    /// less: entries of other environments may still be returned.
    /// </summary>
    Task<IReadOnlyList<RawEntry>> ReadProfileAsync(
        Name profile, Name? environment, CancellationToken cancellationToken);
}
