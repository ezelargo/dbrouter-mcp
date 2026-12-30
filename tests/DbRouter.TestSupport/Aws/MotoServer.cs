using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace DbRouter.TestSupport.Aws;

/// <summary>
/// AWS Secrets Manager emulated in Docker. Starting it points the AWS SDK of this test process to
/// it, with fake keys and without the developer's AWS configuration.
/// </summary>
public sealed class MotoServer : IAsyncDisposable
{
    private const int Port = 5000;

    private IContainer? _container;

    /// <summary>Null when it can be used.</summary>
    public string? SkipReason { get; private set; } = "Not started.";

    /// <summary>What a program needs to use this server.</summary>
    public IReadOnlyDictionary<string, string?> Variables { get; private set; } = new Dictionary<string, string?>();

    public async Task StartAsync()
    {
        try
        {
            _container = new ContainerBuilder("motoserver/moto:5.2.7")
                .WithPortBinding(Port, assignRandomHostPort: true)
                .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(Port).ForPath("/moto-api/")))
                .Build();
            await _container.StartAsync();
        }
        catch (Exception error) when (error.GetType().Name.StartsWith("DockerUnavailable", StringComparison.Ordinal))
        {
            SkipReason = "Docker is not available.";
            return;
        }

        var nowhere = Path.Combine(AppContext.BaseDirectory, "no-aws-configuration");
        Variables = new Dictionary<string, string?>
        {
            ["AWS_ENDPOINT_URL_SECRETS_MANAGER"] = $"http://{_container.Hostname}:{_container.GetMappedPublicPort(Port)}",
            ["AWS_ACCESS_KEY_ID"] = "fake",
            ["AWS_SECRET_ACCESS_KEY"] = "fake",
            ["AWS_REGION"] = "us-east-1",
            ["AWS_PROFILE"] = null,
            ["AWS_CONFIG_FILE"] = nowhere,
            ["AWS_SHARED_CREDENTIALS_FILE"] = nowhere,
        };
        foreach (var (name, value) in Variables)
        {
            Environment.SetEnvironmentVariable(name, value);
        }

        SkipReason = null;
    }

    public async Task CreateAsync(string name, string value)
    {
        using var client = new AmazonSecretsManagerClient();
        await client.CreateSecretAsync(new CreateSecretRequest { Name = name, SecretString = value });
    }

    public async Task ChangeAsync(string name, string value)
    {
        using var client = new AmazonSecretsManagerClient();
        await client.PutSecretValueAsync(new PutSecretValueRequest { SecretId = name, SecretString = value });
    }

    public ValueTask DisposeAsync() => _container?.DisposeAsync() ?? ValueTask.CompletedTask;
}
