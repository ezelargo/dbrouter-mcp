namespace DbRouter.Cli.Tests;

public class ProfilesCommandsTests
{
    private readonly CliHarness _cli = new();

    [Fact]
    public async Task List_counts_connections_and_groups_malformed_entries_last()
    {
        await _cli.GivenAsync("companyA", "a", "b");
        await _cli.GivenAsync("zeta", "a");
        _cli.Store.AddRaw("DBRouter:COMPANYa:not valid", "sentinel");
        _cli.Store.AddRaw("DBRouter:nothing", "sentinel");

        Assert.Equal(ExitCodes.Success, await _cli.RunAsync("profiles list"));
        Assert.Equal(
            """
            PROFILE      CONNECTIONS  INVALID
            companyA     3            1
            zeta         1            0
            (malformed)  1            1

            """.ReplaceLineEndings("\n"),
            _cli.Console.OutText);
    }

    [Fact]
    public async Task List_without_entries_succeeds()
    {
        Assert.Equal(ExitCodes.Success, await _cli.RunAsync("profiles list"));
        Assert.Equal("No DB Router entries found.\n", _cli.Console.OutText);
    }

    [Fact]
    public async Task Remove_deletes_only_that_profile_invalid_entries_included()
    {
        await _cli.GivenAsync("companyA", "a", "b");
        await _cli.GivenAsync("companyA2", "a");
        _cli.Store.AddRaw("DBRouter:companyA:not valid", "");

        Assert.Equal(ExitCodes.Success, await _cli.RunAsync("profiles remove COMPANYA", c => c.Answer("yes")));
        Assert.Contains(
            "To remove from profile 'companyA': a, b, not valid\nRemove profile 'companyA' and its 3 connections? [y/N]",
            _cli.Console.ErrorText,
            StringComparison.Ordinal);
        Assert.Equal(["DBRouter:companyA2:a"], _cli.Store.Targets);
    }

    [Fact]
    public async Task Remove_declined_keeps_everything_and_yes_confirms_in_advance()
    {
        await _cli.GivenAsync("companyA", "a");
        Assert.Equal(ExitCodes.Cancelled, await _cli.RunAsync("profiles remove companyA", c => c.Answer("n")));
        Assert.Contains("and its 1 connection?", _cli.Console.ErrorText, StringComparison.Ordinal);
        Assert.Single(_cli.Store.Targets);

        Assert.Equal(ExitCodes.Success, await _cli.RunAsync("profiles remove companyA --yes"));
        Assert.Empty(_cli.Store.Targets);
    }

    [Fact]
    public async Task Remove_unknown_profile_lists_the_existing_ones()
    {
        await _cli.GivenAsync("companyA", "a");
        Assert.Equal(ExitCodes.Failed, await _cli.RunAsync("profiles remove other --yes"));
        Assert.Contains("Existing profiles: companyA\n", _cli.Console.ErrorText, StringComparison.Ordinal);
        Assert.Single(_cli.Store.Targets);
    }

    [Theory]
    [InlineData("profiles remove --yes")]
    [InlineData("profiles remove * --yes")]
    public async Task Remove_needs_one_valid_profile(string commandLine)
    {
        await _cli.GivenAsync("companyA", "a");
        Assert.Equal(ExitCodes.InvalidUsage, await _cli.RunAsync(commandLine));
        Assert.Single(_cli.Store.Targets);
    }
}
