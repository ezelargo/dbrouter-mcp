using DbRouter.Core.Connections;
using DbRouter.Core.Names;
using DbRouter.Core.Stores;

namespace DbRouter.Stores.AwsSecretsManager;

/// <summary>
/// Reads the connections of a profile from AWS Secrets Manager, one secret per environment named
/// <c>&lt;prefix&gt;&lt;profile&gt;/&lt;environment&gt;</c>. What it read stays only in memory, for the
/// refresh time, and is never used after it.
/// </summary>
public sealed class AwsSecretsSource : IConnectionSource, IRefreshableSource, IDisposable
{
    private const string Repeated = "the name is used more than once in this profile; names must be unique, or use --env";

    private readonly AwsStoreOptions _options;
    private readonly ISecretsClient _client;
    private readonly TimeProvider _time;

    // Calls that arrive together share one read.
    private readonly SemaphoreSlim _turn = new(1);
    private volatile Copy? _copy;

    public AwsSecretsSource(AwsStoreOptions options)
        : this(options, new SecretsClient(options), TimeProvider.System)
    {
    }

    internal AwsSecretsSource(AwsStoreOptions options, ISecretsClient client, TimeProvider time)
    {
        _options = options;
        _client = client;
        _time = time;
    }

    public string Namespace => TargetName.DefaultNamespace;

    public void Invalidate() => _copy = null;

    public void Dispose() => _turn.Dispose();

    public async Task<IReadOnlyList<RawEntry>> ReadProfileAsync(
        Name profile, Name? environment, CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken);
        try
        {
            if (_copy is { } copy
                && copy.Profile.Equals(profile)
                && Equals(copy.Environment, environment)
                && _time.GetElapsedTime(copy.ReadAt) < TimeSpan.FromSeconds(_options.RefreshSeconds))
            {
                return copy.Entries;
            }

            _copy = null;
            var started = _time.GetTimestamp();
            var entries = MarkRepeated(environment is null
                ? await ReadAllAsync(profile, cancellationToken)
                : await ReadOneAsync(profile, environment, cancellationToken));
            _copy = new Copy(profile, environment, started, entries);
            return entries;
        }
        catch (AwsException error)
        {
            throw new StoreException(error.Message);
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>Reads exactly one secret, so that permission for that one is enough.</summary>
    private async Task<IReadOnlyList<RawEntry>> ReadOneAsync(
        Name profile, Name environment, CancellationToken cancellationToken)
    {
        var secret = new Secret($"{_options.SecretPrefix}{profile}/{environment}", profile, environment);
        try
        {
            return await ReadAsync(secret, cancellationToken);
        }
        catch (AwsException error) when (error.Kind == AwsErrorKind.SecretNotFound)
        {
            // Names in AWS tell upper from lower case; ours do not.
            Secret? other;
            try
            {
                other = (await FindAsync(profile, cancellationToken)).FirstOrDefault(s => s.Environment.Equals(environment));
            }
            catch (AwsException)
            {
                other = null;
            }

            if (other is null)
            {
                throw;
            }

            return await ReadAsync(other, cancellationToken);
        }
    }

    private async Task<IReadOnlyList<RawEntry>> ReadAllAsync(Name profile, CancellationToken cancellationToken)
    {
        var secrets = await FindAsync(profile, cancellationToken);
        if (secrets.Count == 0)
        {
            throw new AwsException(
                AwsErrorKind.SecretNotFound, $"No secrets were found in AWS under '{_options.SecretPrefix}{profile}/'.");
        }

        var entries = new List<RawEntry>();
        AwsException? failure = null;
        var failures = 0;
        foreach (var secret in secrets)
        {
            try
            {
                entries.AddRange(await ReadAsync(secret, cancellationToken));
            }
            catch (AwsException error) when (error.Kind is AwsErrorKind.AccessDenied or AwsErrorKind.Other)
            {
                // The other environments can still be used; this one is listed with its reason.
                failure ??= error;
                failures++;
                entries.Add(new RawEntry(
                    $"{TargetName.Prefix(Namespace, secret.Profile)}{secret.Name}", ReadOnlyMemory<byte>.Empty, error.Message));
            }
        }

        return failures == secrets.Count ? throw failure! : entries;
    }

    private async Task<IReadOnlyList<RawEntry>> ReadAsync(Secret secret, CancellationToken cancellationToken)
    {
        var json = await _client.GetAsync(secret.Name, cancellationToken);
        var entries = ProfileSecretDocument.Read(secret.Profile, secret.Environment, json, out var problem);
        return problem is null
            ? entries
            : throw new AwsException(AwsErrorKind.Other, $"Secret '{secret.Name}' cannot be used: {problem}.");
    }

    private async Task<IReadOnlyList<Secret>> FindAsync(Name profile, CancellationToken cancellationToken)
    {
        var found = new List<Secret>();
        foreach (var name in await _client.ListAsync(_options.SecretPrefix, cancellationToken))
        {
            if (name.StartsWith(_options.SecretPrefix, StringComparison.Ordinal)
                && name[_options.SecretPrefix.Length..].Split('/') is [var first, var second]
                && Name.TryCreate(first, out var secretProfile)
                && Name.TryCreate(second, out var environment)
                && secretProfile.Equals(profile))
            {
                found.Add(new Secret(name, secretProfile, environment));
            }
        }

        return [.. found.OrderBy(s => s.Name, StringComparer.Ordinal)];
    }

    /// <summary>
    /// A name found twice, for example in two environments, could reach the wrong database, so none
    /// of them can be used.
    /// </summary>
    private static List<RawEntry> MarkRepeated(IReadOnlyList<RawEntry> entries)
    {
        var repeated = entries
            .GroupBy(e => e.Target, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. entries.Select(e => repeated.Contains(e.Target) ? new RawEntry(e.Target, e.Content, Repeated) : e)];
    }

    private sealed record Secret(string Name, Name Profile, Name Environment);

    private sealed record Copy(Name Profile, Name? Environment, long ReadAt, IReadOnlyList<RawEntry> Entries);
}
