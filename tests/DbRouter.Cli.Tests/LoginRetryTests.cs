using DbRouter.Core.Queries;
using DbRouter.Stores.AwsSecretsManager;
using DbRouter.TestSupport.Aws;

namespace DbRouter.Cli.Tests;

public sealed class LoginRetryTests : IDisposable
{
    private const string Secret = "dbrouter/companyA/dev";
    private const string OldString = "Server=x;Password=sentinel-old";
    private const string NewString = "Server=x;Password=sentinel-new";

    private readonly FakeSecretsClient _aws = new();
    private readonly AwsSecretsSource _source;
    private readonly Fakes.FakeDatabaseProvider _provider = new();
    private readonly ToolHarness _server;

    public LoginRetryTests()
    {
        _aws.Secrets[Secret] = FakeSecretsClient.Document(OldString, "a");
        _source = new AwsSecretsSource(new AwsStoreOptions(), _aws, new ManualTime());
        _server = new ToolHarness(_provider, "dev", source: _source);
        _provider.FailureFor = c => c.ConnectionString == OldString
            ? new QueryException(QueryErrorKind.LoginFailed, "Login failed.")
            : null;
    }

    public void Dispose() => _source.Dispose();

    [Fact]
    public async Task A_password_changed_in_aws_is_used_at_once()
    {
        await _server.ListAsync();
        _aws.Secrets[Secret] = FakeSecretsClient.Document(NewString, "a");
        await _server.ExecuteAsync("a", "DELETE FROM t");
        Assert.Equal([OldString, NewString], _provider.Calls.Select(c => c.Connection.ConnectionString));
        Assert.Equal(2, _aws.Calls.Count);

        // From now on, with the new one.
        await _server.TablesAsync("a");
        Assert.Equal(3, _provider.Calls.Count);
        Assert.Equal(2, _aws.Calls.Count);
    }

    [Fact]
    public async Task Without_a_change_it_is_not_tried_again()
    {
        Assert.Equal("Login failed.", await _server.ExecuteAsync("a", "SELECT 1", fails: true));
        Assert.Single(_provider.Calls);
        Assert.Equal(2, _aws.Calls.Count);
    }

    [Fact]
    public async Task It_is_tried_again_only_once()
    {
        await _server.ListAsync();
        _aws.Secrets[Secret] = FakeSecretsClient.Document(NewString, "a");
        _provider.FailureFor = _ => new QueryException(QueryErrorKind.LoginFailed, "Login failed.");
        await _server.ExecuteAsync("a", "SELECT 1", fails: true);
        Assert.Equal(2, _provider.Calls.Count);
    }

    [Fact]
    public async Task Other_failures_are_not_tried_again()
    {
        await _server.ListAsync();
        _aws.Secrets[Secret] = FakeSecretsClient.Document(NewString, "a");
        _provider.FailureFor = _ => new QueryException(QueryErrorKind.DatabaseError, "Other.");
        await _server.ExecuteAsync("a", "DELETE FROM t", fails: true);
        Assert.Single(_provider.Calls);
        Assert.Single(_aws.Calls);
    }

    [Fact]
    public async Task If_aws_fails_meanwhile_the_login_failure_is_reported_and_then_aws()
    {
        await _server.ListAsync();
        _aws.Failures[""] = new AwsException(AwsErrorKind.SessionExpired, "Expired.");
        Assert.Equal("Login failed.", await _server.ExecuteAsync("a", "SELECT 1", fails: true));
        Assert.Equal("Expired.", await _server.ExecuteAsync("a", "SELECT 1", fails: true));
    }

    [Fact]
    public async Task The_windows_store_is_not_affected()
    {
        var server = new ToolHarness(_provider);
        server.Given("a");
        _provider.FailureFor = _ => new QueryException(QueryErrorKind.LoginFailed, "Login failed.");
        await server.ExecuteAsync("a", "SELECT 1", fails: true);
        Assert.Single(_provider.Calls);
    }
}
