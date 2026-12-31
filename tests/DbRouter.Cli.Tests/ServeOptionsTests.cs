using DbRouter.Cli.Mcp;
using DbRouter.Core.Names;
using DbRouter.Core.Queries;
using DbRouter.Stores.AwsSecretsManager;

namespace DbRouter.Cli.Tests;

public class ServeOptionsTests
{
    private const string Serve = "serve --store windows --profile companyA";

    private const string ServeAws = "serve --store aws --profile companyA";

    private readonly CliHarness _cli = new();

    [Fact]
    public async Task Minimum_configuration_uses_the_defaults()
    {
        Assert.Equal(ExitCodes.Success, await _cli.RunAsync(Serve));
        Assert.Equal(new ServerSettings { Profile = Name.Create("companyA") }, _cli.Served);
        Assert.Empty(_cli.Console.OutText);
    }

    [Fact]
    public async Task Every_setting_is_read()
    {
        Assert.Equal(
            ExitCodes.Success,
            await _cli.RunAsync(Serve + " --env prod --read-only --max-rows 1 --timeout 2 --max-cell-chars 30 --max-binary-bytes 0 --max-concurrency 5 --log-sql --show-sql short --show-sql-chars 40"));
        Assert.Equal(
            new ServerSettings
            {
                Profile = Name.Create("companyA"),
                Environment = Name.Create("prod"),
                ReadOnly = true,
                Notice = new CallNotice { Sql = ShowSql.Short, Chars = 40 },
                Query = new QueryOptions
                {
                    MaxRows = 1, TimeoutSeconds = 2, MaxCellChars = 30, MaxBinaryBytes = 0, MaxConcurrency = 5, LogSql = true,
                },
            },
            _cli.Served);
    }

    [Fact]
    public async Task Aws_is_configured_without_secrets()
    {
        // Works on any system: only the Windows store needs Windows.
        _cli.IsWindows = false;
        Assert.Equal(ExitCodes.Success, await _cli.RunAsync("serve --store AWS --profile companyA"));
        Assert.Equal(new AwsStoreOptions(), _cli.Served!.Aws);

        await _cli.RunAsync(
            "serve --store aws --profile companyA --aws-profile team-prod --aws-region eu-west-1 --secret-prefix team/db/ --aws-refresh 0");
        Assert.Equal(
            new AwsStoreOptions { Profile = "team-prod", Region = "eu-west-1", SecretPrefix = "team/db/", RefreshSeconds = 0 },
            _cli.Served.Aws);
    }

    [Fact]
    public async Task Management_is_off_unless_asked_for()
    {
        await _cli.RunAsync(Serve);
        Assert.False(_cli.Served!.Manage);

        Assert.Equal(ExitCodes.Success, await _cli.RunAsync(Serve + " --manage --confirm-timeout 30"));
        Assert.Equal((true, 30), (_cli.Served.Manage, _cli.Served.ConfirmTimeoutSeconds));
    }

    [Theory]
    [InlineData("serve --profile companyA", "--store")]
    [InlineData("serve --store windows", "--profile")]
    [InlineData("serve --store other --profile companyA", "Not a known store. Use windows or aws.")]
    [InlineData("serve --store windows --profile a:b", "Not a valid value for --profile.")]
    [InlineData(Serve + " --env a:b", "Not a valid value for --env.")]
    [InlineData(Serve + " --show-sql all", "--show-sql must be none, short or full.")]
    [InlineData(Serve + " --show-sql-chars 9", "--show-sql-chars must be a whole number from 10 to 5000.")]
    [InlineData(Serve + " --max-rows 0", "--max-rows must be a whole number from 1 to 100000.")]
    [InlineData(Serve + " --max-rows 100001", "--max-rows must be")]
    [InlineData(Serve + " --timeout 0", "--timeout must be a whole number from 1 to 3600.")]
    [InlineData(Serve + " --timeout 1.5", "--timeout must be")]
    [InlineData(Serve + " --max-cell-chars 9", "--max-cell-chars must be")]
    [InlineData(Serve + " --max-binary-bytes -1", "--max-binary-bytes must be")]
    [InlineData(Serve + " --max-concurrency many", "--max-concurrency must be")]
    [InlineData(Serve + " --manage --read-only", "--manage cannot be used with --read-only.")]
    [InlineData(Serve + " --manage --confirm-timeout 29", "--confirm-timeout must be a whole number from 30 to 3600.")]
    [InlineData(Serve + " --aws-profile p", "--aws-profile can only be used with --store aws.")]
    [InlineData(Serve + " --aws-region r", "--aws-region can only be used with --store aws.")]
    [InlineData(Serve + " --secret-prefix p/", "--secret-prefix can only be used with --store aws.")]
    [InlineData(Serve + " --aws-refresh 1", "--aws-refresh can only be used with --store aws.")]
    [InlineData(ServeAws + " --aws-refresh 86401", "--aws-refresh must be a whole number from 0 to 86400.")]
    [InlineData(ServeAws + " --aws-profile a;b", "Not a valid value for --aws-profile.")]
    [InlineData(ServeAws + " --aws-region a.b", "Not a valid value for --aws-region.")]
    [InlineData(ServeAws + " --secret-prefix a*", "Not a valid value for --secret-prefix.")]
    [InlineData(ServeAws + " --manage", "--manage cannot be used with --store aws.")]
    [InlineData(Serve + " --unknown", "")]
    public async Task Wrong_configuration_does_not_start(string commandLine, string message)
    {
        Assert.Equal(ExitCodes.InvalidUsage, await _cli.RunAsync(commandLine));
        Assert.Contains(message, _cli.Console.ErrorText, StringComparison.Ordinal);
        Assert.Empty(_cli.Console.OutText);
        Assert.Null(_cli.Served);
    }
}
