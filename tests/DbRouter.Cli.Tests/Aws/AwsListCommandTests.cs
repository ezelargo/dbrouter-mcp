using DbRouter.Stores.AwsSecretsManager;
using DbRouter.TestSupport.Aws;

namespace DbRouter.Cli.Tests.Aws;

public class AwsListCommandTests
{
    private const string List = "connections list --store aws --profile companyA";

    private readonly CliHarness _cli = new() { IsWindows = false };
    private readonly FakeSecretsClient _aws = new();
    private AwsStoreOptions? _options;

    public AwsListCommandTests()
    {
        _cli.Store.Failure = "The Windows store must not be used.";
        _cli.AwsSource = options =>
        {
            _options = options;
            return new AwsSecretsSource(options, _aws, TimeProvider.System);
        };
        _aws.Secrets["dbrouter/companyA/prod"] = FakeSecretsClient.Document(CliHarness.Secret, "a_prod:clientA");
        _aws.Secrets["dbrouter/companyA/dev"] = FakeSecretsClient.Document(CliHarness.Secret, "shared_dev");
    }

    private async Task<string> RunAsync(string commandLine, int exitCode = ExitCodes.Success)
    {
        Assert.Equal(exitCode, await _cli.RunAsync(commandLine));
        var text = _cli.Console.OutText + _cli.Console.ErrorText;
        Assert.DoesNotContain("sentinel", text, StringComparison.Ordinal);
        return text;
    }

    [Fact]
    public async Task Lists_every_environment_of_the_profile() => Assert.Equal(
        """
        NAME        TENANT   ENGINE     ENV   ACCESS      STATUS
        a_prod      clientA  sqlserver  prod  read-only   ok
        shared_dev  -        sqlserver  dev   read-write  ok

        """.ReplaceLineEndings("\n"),
        await RunAsync(List));

    [Fact]
    public async Task Filters_and_details()
    {
        Assert.DoesNotContain("shared_dev", await RunAsync(List + " --env prod"), StringComparison.Ordinal);
        Assert.Equal(["dbrouter/companyA/prod"], _aws.Calls);
        Assert.DoesNotContain("shared_dev", await RunAsync(List + " --tenant clientA"), StringComparison.Ordinal);
        Assert.Contains("example-host", await RunAsync(List + " --details"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reads_where_it_is_told()
    {
        await RunAsync(List + " --aws-profile team --aws-region eu-west-1 --secret-prefix x/", ExitCodes.Failed);
        Assert.Equal(new AwsStoreOptions { Profile = "team", Region = "eu-west-1", SecretPrefix = "x/" }, _options);
    }

    [Fact]
    public async Task Failures_are_explained()
    {
        Assert.Equal(
            "Secret 'dbrouter/companyA/test' was not found in AWS.\n", await RunAsync(List + " --env test", ExitCodes.Failed));
        _aws.Secrets["dbrouter/companyA/empty"] = FakeSecretsClient.Document("");
        Assert.Equal("Profile 'companyA' has no connections in AWS.\n", await RunAsync(List + " --env empty", ExitCodes.Failed));
    }

    [Fact]
    public async Task Environment_filter_also_works_with_the_windows_store()
    {
        var cli = new CliHarness();
        await cli.GivenAsync("companyA", "a");
        Assert.Equal(ExitCodes.Success, await cli.RunAsync("connections list --profile companyA --env DEV"));
        Assert.Contains("sqlserver", cli.Console.OutText, StringComparison.Ordinal);
        await cli.RunAsync("connections list --profile companyA --env prod");
        Assert.Equal("No connections for environment 'prod' in profile 'companyA'.\n", cli.Console.OutText);
        Assert.Equal(ExitCodes.InvalidUsage, await cli.RunAsync("connections list --profile companyA --aws-region x"));
    }

    [Theory]
    [InlineData("connections add a --profile companyA --env dev")]
    [InlineData("connections remove a --profile companyA --yes")]
    [InlineData("profiles list")]
    [InlineData("profiles remove companyA --yes")]
    [InlineData("purge --yes")]
    public async Task Nothing_else_works_on_aws(string commandLine)
    {
        Assert.StartsWith(
            "Connections in AWS are managed by your infrastructure team; this tool only reads them.\n",
            await RunAsync(commandLine + " --store aws", ExitCodes.InvalidUsage),
            StringComparison.Ordinal);

        var windows = new CliHarness { IsWindows = false };
        Assert.Equal(ExitCodes.Failed, await windows.RunAsync(commandLine + " --store windows"));
        Assert.Equal(CliApp.NotWindows + "\n", windows.Console.ErrorText);
    }
}
