using System.Text.Json;
using DbRouter.Stores.AwsSecretsManager;

namespace DbRouter.TestSupport.Aws;

/// <summary>AWS in memory, recording what was asked.</summary>
internal sealed class FakeSecretsClient : ISecretsClient
{
    public Dictionary<string, string?> Secrets { get; } = new(StringComparer.Ordinal);

    /// <summary>What was asked, in order; a list shows as "list &lt;prefix&gt;".</summary>
    public List<string> Calls { get; } = [];

    /// <summary>Failure for a secret name, or for "list"; "" is every call.</summary>
    public Dictionary<string, AwsException> Failures { get; } = new(StringComparer.Ordinal);

    public async Task<string?> GetAsync(string name, CancellationToken cancellationToken)
    {
        lock (Calls)
        {
            Calls.Add(name);
        }

        await Task.Yield();
        ThrowFor(name);
        return Secrets.TryGetValue(name, out var value) ? value : throw AwsErrorMapper.SecretNotFound(name);
    }

    public Task<IReadOnlyList<string>> ListAsync(string prefix, CancellationToken cancellationToken)
    {
        Calls.Add($"list {prefix}");
        ThrowFor("list");
        return Task.FromResult<IReadOnlyList<string>>([.. Secrets.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal))]);
    }

    /// <summary>A secret document; each connection is "name", writable, or "name:tenant", read-only.</summary>
    public static string Document(string connectionString, params string[] connections) => JsonSerializer.Serialize(new
    {
        formatVersion = 1,
        connections = connections.Select(c => c.Split(':')).ToDictionary(
            c => c[0],
            c => new { engine = "sqlserver", tenant = c.Length > 1 ? c[1] : null, readOnly = c.Length > 1, connectionString }),
    });

    private void ThrowFor(string call)
    {
        if (Failures.TryGetValue("", out var failure) || Failures.TryGetValue(call, out failure))
        {
            throw failure;
        }
    }
}

/// <summary>A clock that only moves when told.</summary>
internal sealed class ManualTime : TimeProvider
{
    private long _now;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _now;

    public void Advance(TimeSpan time) => _now += time.Ticks;
}
