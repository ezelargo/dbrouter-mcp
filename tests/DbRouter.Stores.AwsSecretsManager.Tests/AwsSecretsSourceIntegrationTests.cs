using Amazon.Runtime;
using DbRouter.Core.Names;
using DbRouter.Core.Stores;
using DbRouter.TestSupport.Aws;

namespace DbRouter.Stores.AwsSecretsManager.Tests;

public sealed class MotoFixture : IAsyncLifetime
{
    public MotoServer Server { get; } = new();

    public async ValueTask InitializeAsync() => await Server.StartAsync();

    public ValueTask DisposeAsync() => Server.DisposeAsync();
}

/// <summary>With the real SDK against an emulated AWS.</summary>
public sealed class AwsSecretsSourceIntegrationTests(MotoFixture moto) : IClassFixture<MotoFixture>
{
    private readonly string _profile = "company" + Guid.NewGuid().ToString("N");

    private static async Task<string[]> NamesAsync(AwsSecretsSource source, string profile, string? environment) =>
    [
        .. (await source.ReadProfileAsync(
                Name.Create(profile), environment is null ? null : Name.Create(environment), TestContext.Current.CancellationToken))
            .Select(e => e.Target.Split(':')[2]),
    ];

    private async Task GivenAsync()
    {
        Assert.SkipWhen(moto.Server.SkipReason is not null, moto.Server.SkipReason ?? "");
        await moto.Server.CreateAsync($"dbrouter/{_profile}/prod", FakeSecretsClient.Document("Server=x", "a_prod"));
        await moto.Server.CreateAsync($"dbrouter/{_profile}/dev", FakeSecretsClient.Document("Server=x", "a_dev", "b_dev"));
    }

    [Fact]
    public async Task Finds_reads_and_refreshes_secrets()
    {
        await GivenAsync();
        using var source = new AwsSecretsSource(new AwsStoreOptions { RefreshSeconds = 1 });
        Assert.Equal(["a_prod"], await NamesAsync(source, _profile, "prod"));
        Assert.Equal(["a_prod"], await NamesAsync(source, _profile.ToUpperInvariant(), "PROD"));
        Assert.Equal(["a_dev", "b_dev", "a_prod"], await NamesAsync(source, _profile, null));

        await moto.Server.ChangeAsync($"dbrouter/{_profile}/prod", FakeSecretsClient.Document("Server=x", "changed"));
        await Task.Delay(1100, TestContext.Current.CancellationToken);
        Assert.Equal(["changed"], await NamesAsync(source, _profile, "prod"));
    }

    [Fact]
    public async Task Reads_every_page_of_the_list()
    {
        await GivenAsync();
        await Task.WhenAll(Enumerable.Range(0, 120).Select(i =>
            moto.Server.CreateAsync($"many/{_profile}/e{i}", FakeSecretsClient.Document("Server=x", $"c{i}"))));
        using var source = new AwsSecretsSource(new AwsStoreOptions { SecretPrefix = "many/" });
        Assert.Equal(120, (await NamesAsync(source, _profile, null)).Length);
    }

    [Fact]
    public async Task A_missing_secret_is_named()
    {
        await GivenAsync();
        using var source = new AwsSecretsSource(new AwsStoreOptions());
        var error = await Assert.ThrowsAsync<StoreException>(() => NamesAsync(source, _profile, "test"));
        Assert.Equal($"Secret 'dbrouter/{_profile}/test' was not found in AWS.", error.Message);
    }

    [Fact]
    public async Task After_signing_in_again_the_next_call_works()
    {
        await GivenAsync();
        var expired = true;
        var options = new AwsStoreOptions { Profile = "team-dev" };
        using var source = new AwsSecretsSource(
            options,
            new SecretsClient(options, () => expired ? new ExpiredCredentials() : new BasicAWSCredentials("fake", "fake")),
            TimeProvider.System);

        for (var i = 0; i < 2; i++)
        {
            var error = await Assert.ThrowsAsync<StoreException>(() => NamesAsync(source, _profile, "prod"));
            Assert.Equal("AWS session expired for profile 'team-dev'. Run: aws sso login --profile team-dev", error.Message);
        }

        expired = false;
        Assert.Equal(["a_prod"], await NamesAsync(source, _profile, "prod"));
    }

    private sealed class ExpiredCredentials : AWSCredentials
    {
        public override ImmutableCredentials GetCredentials() =>
            throw new AmazonNonRecoverableCredentialsException("sentinel text of the SDK");
    }
}
