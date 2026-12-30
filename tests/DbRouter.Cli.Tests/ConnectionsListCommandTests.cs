namespace DbRouter.Cli.Tests;

public class ConnectionsListCommandTests
{
    private readonly CliHarness _cli = new();

    private async Task GivenConnectionsAsync()
    {
        foreach (var options in (string[])
            [
                "clientB_dev --env dev --tenant clientB",
                "clientA_prod --env prod --tenant clientA",
                "clientA_dev --env dev --tenant clientA --writable",
                "central --env prod",
            ])
        {
            Assert.Equal(
                ExitCodes.Success,
                await _cli.RunAsync($"connections add {options} --profile companyA", c => c.Answer(CliHarness.Secret)));
        }
    }

    private void AssertNoCredentialShown() =>
        Assert.DoesNotContain("sentinel", _cli.Console.OutText + _cli.Console.ErrorText, StringComparison.Ordinal);

    [Fact]
    public async Task Shows_every_connection_sorted_without_secrets()
    {
        await GivenConnectionsAsync();
        _cli.Store.AddRaw("DBRouter:companyA:clientA_old", "sentinel");

        Assert.Equal(ExitCodes.Success, await _cli.RunAsync("connections list --profile COMPANYA"));
        Assert.Equal(
            """
            NAME          TENANT   ENGINE     ENV   ACCESS      STATUS
            central       -        sqlserver  prod  read-only   ok
            clientA_dev   clientA  sqlserver  dev   read-write  ok
            clientA_old   -        -          -     -           invalid: not a valid definition
            clientA_prod  clientA  sqlserver  prod  read-only   ok
            clientB_dev   clientB  sqlserver  dev   read-only   ok

            """.ReplaceLineEndings("\n"),
            _cli.Console.OutText);
        Assert.DoesNotContain("example-host", _cli.Console.OutText, StringComparison.Ordinal);
        AssertNoCredentialShown();
    }

    [Fact]
    public async Task Filters_by_tenant_ignoring_case()
    {
        await GivenConnectionsAsync();

        Assert.Equal(ExitCodes.Success, await _cli.RunAsync("connections list --profile companyA --tenant CLIENTb"));
        Assert.Contains("clientB_dev", _cli.Console.OutText, StringComparison.Ordinal);
        Assert.DoesNotContain("clientA", _cli.Console.OutText, StringComparison.Ordinal);
        Assert.DoesNotContain("central", _cli.Console.OutText, StringComparison.Ordinal);

        Assert.Equal(ExitCodes.Success, await _cli.RunAsync("connections list --profile companyA --tenant nobody"));
        Assert.Equal("No connections for tenant 'nobody' in profile 'companyA'.\n", _cli.Console.OutText);
    }

    [Fact]
    public async Task Details_add_only_server_and_database()
    {
        await GivenConnectionsAsync();
        await _cli.RunAsync(
            "connections add no_db --profile companyA --env dev", c => c.Answer("Server=example-host;App=sentinel"));

        Assert.Equal(ExitCodes.Success, await _cli.RunAsync("connections list --profile companyA --details"));
        var lines = _cli.Console.OutText.Split('\n');
        Assert.Equal("NAME          TENANT   ENGINE     ENV   ACCESS      SERVER        DATABASE  STATUS", lines[0]);
        Assert.Equal("clientA_dev   clientA  sqlserver  dev   read-write  example-host  clientA   ok", lines[2]);
        Assert.Equal("no_db         -        sqlserver  dev   read-only   example-host  -         ok", lines[5]);
        AssertNoCredentialShown();
    }

    [Fact]
    public async Task Unknown_profile_lists_the_existing_ones()
    {
        Assert.Equal(ExitCodes.Failed, await _cli.RunAsync("connections list --profile missing"));
        Assert.Contains("There are no profiles yet", _cli.Console.ErrorText, StringComparison.Ordinal);

        await GivenConnectionsAsync();
        _cli.Store.AddRaw("DBRouter:another:x", "");
        _cli.Store.AddRaw("DBRouter:broken", "");
        Assert.Equal(ExitCodes.Failed, await _cli.RunAsync("connections list --profile company"));
        Assert.Contains("Existing profiles: another, companyA\n", _cli.Console.ErrorText, StringComparison.Ordinal);
        Assert.Empty(_cli.Console.OutText);
    }

    [Fact]
    public async Task Names_written_by_other_programs_cannot_disguise_the_output()
    {
        _cli.Store.AddRaw("DBRouter:companyA:x\u001b[2J", "");
        Assert.Equal(ExitCodes.Success, await _cli.RunAsync("connections list --profile companyA"));
        Assert.Contains("x?[2J", _cli.Console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Profile_is_required()
    {
        Assert.Equal(ExitCodes.InvalidUsage, await _cli.RunAsync("connections list"));
        Assert.Contains("--profile", _cli.Console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fails_outside_windows()
    {
        _cli.IsWindows = false;
        Assert.Equal(ExitCodes.Failed, await _cli.RunAsync("connections list --profile companyA"));
        Assert.Equal(CliApp.NotWindows + "\n", _cli.Console.ErrorText);
    }
}
