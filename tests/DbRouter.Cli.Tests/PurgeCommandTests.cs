namespace DbRouter.Cli.Tests;

public class PurgeCommandTests
{
    private readonly CliHarness _cli = new();

    private async Task GivenEntriesAsync()
    {
        await _cli.GivenAsync("companyA", "a");
        _cli.Store.AddRaw("DBRouter:nothing\u001b[2J", "sentinel");
    }

    [Fact]
    public async Task Lists_and_removes_everything_malformed_included()
    {
        await GivenEntriesAsync();
        Assert.Equal(ExitCodes.Success, await _cli.RunAsync("purge", c => c.Answer("y")));
        Assert.StartsWith(
            "To remove:\n  DBRouter:companyA:a\n  DBRouter:nothing?[2J\nRemove all 2 DB Router entries? [y/N]",
            _cli.Console.ErrorText,
            StringComparison.Ordinal);
        Assert.Equal("Removed 2 DB Router entries.\n", _cli.Console.OutText);
        Assert.Empty(_cli.Store.Targets);
    }

    [Fact]
    public async Task Declined_keeps_everything()
    {
        await GivenEntriesAsync();
        Assert.Equal(ExitCodes.Cancelled, await _cli.RunAsync("purge", c => c.Answer("n")));
        Assert.Equal(2, _cli.Store.Targets.Count());
    }

    [Fact]
    public async Task Without_a_terminal_needs_yes()
    {
        await GivenEntriesAsync();
        Assert.Equal(ExitCodes.InvalidUsage, await _cli.RunAsync("purge", c => c.IsInteractive = false));
        Assert.Equal(2, _cli.Store.Targets.Count());
        Assert.Equal(ExitCodes.Success, await _cli.RunAsync("purge --yes", c => c.IsInteractive = false));
        Assert.Empty(_cli.Store.Targets);
    }

    [Fact]
    public async Task Nothing_to_remove_succeeds()
    {
        Assert.Equal(ExitCodes.Success, await _cli.RunAsync("purge"));
        Assert.Equal("No DB Router entries found.\n", _cli.Console.OutText);
    }
}
