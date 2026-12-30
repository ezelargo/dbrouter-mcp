using Amazon;
using Amazon.Runtime;
using Amazon.Runtime.CredentialManagement;
using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;

namespace DbRouter.Stores.AwsSecretsManager;

/// <summary>The two things needed from AWS. Failures are thrown as <see cref="AwsException"/>.</summary>
internal interface ISecretsClient
{
    /// <summary>The value of a secret; null when it holds no text.</summary>
    Task<string?> GetAsync(string name, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> ListAsync(string prefix, CancellationToken cancellationToken);
}

/// <summary>Reads AWS with the credentials the developer already has. Nothing happens until the first call.</summary>
/// <param name="credentials">Only for tests: replaces the AWS configuration.</param>
internal sealed class SecretsClient(AwsStoreOptions options, Func<AWSCredentials>? credentials = null) : ISecretsClient
{
    private volatile IAmazonSecretsManager? _client;

    public Task<string?> GetAsync(string name, CancellationToken cancellationToken) => RunAsync<string?>(
        name,
        async client => (await client.GetSecretValueAsync(
            new GetSecretValueRequest { SecretId = name }, cancellationToken)).SecretString,
        cancellationToken);

    public Task<IReadOnlyList<string>> ListAsync(string prefix, CancellationToken cancellationToken) =>
        RunAsync<IReadOnlyList<string>>(
            null,
            async client =>
            {
                var names = new List<string>();
                var request = new ListSecretsRequest
                {
                    Filters = [new Filter { Key = FilterNameStringType.Name, Values = [prefix] }],
                };
                do
                {
                    var page = await client.ListSecretsAsync(request, cancellationToken);
                    names.AddRange((page.SecretList ?? []).Select(s => s.Name));
                    request.NextToken = page.NextToken;
                }
                while (!string.IsNullOrEmpty(request.NextToken));

                return names;
            },
            cancellationToken);

    private async Task<T> RunAsync<T>(
        string? secret, Func<IAmazonSecretsManager, Task<T>> action, CancellationToken cancellationToken)
    {
        try
        {
            return await action(_client ??= Create());
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception error)
        {
            // The next call starts over, so that a new login or a changed configuration is seen.
            _client = null;
            throw error as AwsException ?? AwsErrorMapper.Map(error, options.Profile, secret);
        }
    }

    private AmazonSecretsManagerClient Create()
    {
        var region = options.Region is null ? null : RegionEndpoint.GetBySystemName(options.Region);
        var own = credentials?.Invoke();
        if (own is null && options.Profile is { } name)
        {
            var chain = new CredentialProfileStoreChain();
            if (!chain.TryGetProfile(name, out var profile) || !chain.TryGetAWSCredentials(name, out own))
            {
                throw AwsErrorMapper.ProfileNotFound(name);
            }

            region ??= profile.Region;
        }

        var configuration = new AmazonSecretsManagerConfig
        {
            RegionEndpoint = region ?? FallbackRegionFactory.GetRegionEndpoint() ?? throw AwsErrorMapper.NoRegion(),
            Timeout = TimeSpan.FromSeconds(10),
            MaxErrorRetry = 2,
        };
        return own is null
            ? new AmazonSecretsManagerClient(configuration)
            : new AmazonSecretsManagerClient(own, configuration);
    }
}
