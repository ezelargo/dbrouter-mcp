using DbRouter.Core.Names;
using DbRouter.Core.Stores;
using DbRouter.TestSupport.Aws;

namespace DbRouter.Stores.AwsSecretsManager.Tests;

public sealed class AwsSecretsSourceTests : IDisposable
{
    private const string Prod = "dbrouter/companyA/prod";
    private const string Dev = "dbrouter/companyA/dev";

    private readonly FakeSecretsClient _aws = new();
    private readonly ManualTime _time = new();
    private readonly AwsSecretsSource _source;

    public AwsSecretsSourceTests()
    {
        _aws.Secrets[Prod] = FakeSecretsClient.Document("Server=x", "a_prod", "b_prod");
        _aws.Secrets[Dev] = FakeSecretsClient.Document("Server=x", "a_dev");
        _aws.Secrets["dbrouter/companyAB/prod"] = FakeSecretsClient.Document("Server=x", "other");
        _aws.Secrets["dbrouter/companyA/prod/extra"] = "not ours";
        _source = new AwsSecretsSource(new AwsStoreOptions(), _aws, _time);
    }

    public void Dispose() => _source.Dispose();

    private async Task<string[]> NamesAsync(string? environment, string profile = "companyA", AwsSecretsSource? source = null) =>
    [
        .. (await (source ?? _source).ReadProfileAsync(
                Name.Create(profile), environment is null ? null : Name.Create(environment), TestContext.Current.CancellationToken))
            .Select(e => e.Problem is null ? e.Target : $"{e.Target} ({e.Problem})"),
    ];

    private async Task<string> FailsAsync(string? environment, string profile = "companyA") =>
        (await Assert.ThrowsAsync<StoreException>(() => NamesAsync(environment, profile))).Message;

    [Fact]
    public async Task With_an_environment_reads_exactly_that_secret_and_only_when_asked()
    {
        Assert.Empty(_aws.Calls);
        Assert.Equal(["DBRouter:companyA:a_prod", "DBRouter:companyA:b_prod"], await NamesAsync("prod"));
        Assert.Equal([Prod], _aws.Calls);
    }

    [Fact]
    public async Task Without_an_environment_reads_every_one_of_the_profile()
    {
        Assert.Equal(
            ["DBRouter:companyA:a_dev", "DBRouter:companyA:a_prod", "DBRouter:companyA:b_prod"], await NamesAsync(null));
        Assert.Equal(["list dbrouter/", Dev, Prod], _aws.Calls);
    }

    [Fact]
    public async Task Case_does_not_matter()
    {
        Assert.Equal(["DBRouter:companyA:a_dev"], await NamesAsync("DEV", "COMPANYA"));
        Assert.Equal(3, (await NamesAsync(null, "companya")).Length);
    }

    [Fact]
    public async Task Calls_share_what_was_read_until_the_refresh_time()
    {
        await Task.WhenAll(Enumerable.Range(0, 24).Select(_ => NamesAsync("prod")));
        _time.Advance(TimeSpan.FromSeconds(299));
        await NamesAsync("prod");
        Assert.Single(_aws.Calls);

        _aws.Secrets[Prod] = FakeSecretsClient.Document("Server=x", "new");
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(["DBRouter:companyA:new"], await NamesAsync("prod"));
        Assert.Equal(2, _aws.Calls.Count);
    }

    [Fact]
    public async Task Refresh_zero_reads_on_every_call()
    {
        using var source = new AwsSecretsSource(new AwsStoreOptions { RefreshSeconds = 0 }, _aws, _time);
        await NamesAsync("prod", source: source);
        await NamesAsync("prod", source: source);
        Assert.Equal(2, _aws.Calls.Count);
    }

    [Fact]
    public async Task Old_data_is_never_used_when_the_refresh_fails()
    {
        await NamesAsync("prod");
        _aws.Failures[""] = new AwsException(AwsErrorKind.Unreachable, "AWS could not be reached.");
        Assert.Equal(2, (await NamesAsync("prod")).Length);

        _time.Advance(TimeSpan.FromSeconds(300));
        Assert.Equal("AWS could not be reached.", await FailsAsync("prod"));
        _aws.Failures.Clear();
        Assert.Equal(2, (await NamesAsync("prod")).Length);
    }

    [Fact]
    public async Task Invalidating_forces_a_read()
    {
        await NamesAsync("prod");
        _source.Invalidate();
        await NamesAsync("prod");
        Assert.Equal(2, _aws.Calls.Count);
    }

    [Fact]
    public async Task A_missing_secret_is_named_even_without_permission_to_list()
    {
        const string message = "Secret 'dbrouter/companyA/test' was not found in AWS.";
        Assert.Equal(message, await FailsAsync("test"));
        _aws.Failures["list"] = new AwsException(AwsErrorKind.AccessDenied, "no list");
        Assert.Equal(message, await FailsAsync("test"));
        Assert.Equal("no list", await FailsAsync(null));
        _aws.Failures.Clear();
        Assert.Equal("No secrets were found in AWS under 'dbrouter/nobody/'.", await FailsAsync(null, "nobody"));
    }

    [Fact]
    public async Task One_environment_without_access_does_not_hide_the_others()
    {
        _aws.Failures[Prod] = new AwsException(AwsErrorKind.AccessDenied, "denied");
        Assert.Equal(["DBRouter:companyA:a_dev", $"DBRouter:companyA:{Prod} (denied)"], await NamesAsync(null));
        Assert.Equal("denied", await FailsAsync("prod"));

        _aws.Failures[Dev] = _aws.Failures[Prod];
        _source.Invalidate();
        Assert.Equal("denied", await FailsAsync(null));
    }

    [Fact]
    public async Task An_expired_session_is_never_taken_for_a_missing_environment()
    {
        _aws.Failures[Prod] = new AwsException(AwsErrorKind.SessionExpired, "expired");
        Assert.Equal("expired", await FailsAsync(null));
    }

    [Fact]
    public async Task A_wrong_document_is_named()
    {
        _aws.Secrets[Prod] = "{ sentinel";
        const string message = $"Secret '{Prod}' cannot be used: not a valid definition.";
        Assert.Equal(message, await FailsAsync("prod"));
        Assert.Equal(["DBRouter:companyA:a_dev", $"DBRouter:companyA:{Prod} ({message})"], await NamesAsync(null));
    }

    [Fact]
    public async Task A_name_used_in_two_environments_cannot_be_used_without_choosing_one()
    {
        _aws.Secrets[Dev] = FakeSecretsClient.Document("Server=x", "A_PROD", "a_dev");
        var names = await NamesAsync(null);
        Assert.Equal(2, names.Count(n => n.Contains("(the name is used more than once", StringComparison.Ordinal)));
        Assert.Contains("DBRouter:companyA:a_dev", names);
        Assert.Equal(["DBRouter:companyA:a_prod", "DBRouter:companyA:b_prod"], await NamesAsync("prod"));
    }
}
