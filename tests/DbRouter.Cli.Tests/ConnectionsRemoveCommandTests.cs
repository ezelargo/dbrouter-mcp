namespace DbRouter.Cli.Tests;

public class ConnectionsRemoveCommandTests
{
    private const string Remove = "connections remove clientA_dev --profile companyA";
    private const string Target = "DBRouter:companyA:clientA_dev";

    private readonly CliHarness _cli = new();

    [Fact]
    public async Task Shows_what_goes_and_removes_only_that_after_confirming()
    {
        await _cli.GivenAsync("companyA", "clientA_dev", "clientA_dev2");
        await _cli.GivenAsync("companyB", "clientA_dev");

        Assert.Equal(
            ExitCodes.Success,
            await _cli.RunAsync("connections remove CLIENTA_DEV --profile COMPANYA", c => c.Answer("y")));

        Assert.Contains(
            "To remove: 'clientA_dev' in profile 'companyA'.\nRemove 1 connection? [y/N]",
            _cli.Console.ErrorText,
            StringComparison.Ordinal);
        Assert.Equal("Removed connection 'clientA_dev' from profile 'companyA'.\n", _cli.Console.OutText);
        Assert.Equal(["DBRouter:companyA:clientA_dev2", "DBRouter:companyB:clientA_dev"], _cli.Store.Targets.Order());
    }

    [Fact]
    public async Task Declining_keeps_it()
    {
        await _cli.GivenAsync("companyA", "clientA_dev");
        Assert.Equal(ExitCodes.Cancelled, await _cli.RunAsync(Remove, c => c.Answer("")));
        Assert.Equal([Target], _cli.Store.Targets);
    }

    [Fact]
    public async Task Without_a_terminal_needs_yes()
    {
        await _cli.GivenAsync("companyA", "clientA_dev");
        Assert.Equal(ExitCodes.InvalidUsage, await _cli.RunAsync(Remove, c => c.IsInteractive = false));
        Assert.Equal([Target], _cli.Store.Targets);

        Assert.Equal(ExitCodes.Success, await _cli.RunAsync(Remove + " --yes", c => c.IsInteractive = false));
        Assert.Empty(_cli.Store.Targets);
    }

    [Fact]
    public async Task Unknown_name_lists_the_existing_ones()
    {
        await _cli.GivenAsync("companyA", "b", "a");
        Assert.Equal(ExitCodes.Failed, await _cli.RunAsync(Remove));
        Assert.Contains("Existing connections: a, b\n", _cli.Console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unknown_profile_lists_the_existing_ones()
    {
        await _cli.GivenAsync("companyB", "a");
        Assert.Equal(ExitCodes.Failed, await _cli.RunAsync(Remove));
        Assert.Contains("Existing profiles: companyB\n", _cli.Console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Removes_an_invalid_entry_with_a_valid_name()
    {
        _cli.Store.AddRaw(Target, "sentinel");
        Assert.Equal(ExitCodes.Success, await _cli.RunAsync(Remove + " --yes"));
        Assert.Empty(_cli.Store.Targets);
    }

    [Fact]
    public async Task Profile_is_required() =>
        Assert.Equal(ExitCodes.InvalidUsage, await _cli.RunAsync("connections remove clientA_dev --yes"));
}
