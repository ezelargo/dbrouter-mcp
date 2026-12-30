namespace DbRouter.Cli.Tests;

public class PlatformTests
{
    [Theory]
    [InlineData("connections add a --profile companyA --env dev")]
    [InlineData("connections list --profile companyA")]
    [InlineData("connections remove a --profile companyA --yes")]
    [InlineData("profiles list")]
    [InlineData("profiles remove companyA --yes")]
    [InlineData("purge --yes")]
    [InlineData("serve --store windows --profile companyA")]
    [InlineData("confirm-window some-pipe")]
    public async Task Every_store_command_fails_clearly_outside_windows(string commandLine)
    {
        var cli = new CliHarness { IsWindows = false };
        cli.Store.Failure = "The store must not be used.";

        Assert.Equal(ExitCodes.Failed, await cli.RunAsync(commandLine));
        Assert.Equal("Windows Credential Manager is only available on Windows.\n", cli.Console.ErrorText);
        Assert.Empty(cli.Console.OutText);
    }
}
