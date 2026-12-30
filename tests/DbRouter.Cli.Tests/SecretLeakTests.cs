using DbRouter.TestSupport;

namespace DbRouter.Cli.Tests;

/// <summary>Runs every command with recognizable secrets and checks that none is ever printed.</summary>
public class SecretLeakTests
{
    // Every value but the server and database, which --details may show, holds the sentinel.
    private const string Secret =
        "Server=example-host;Database=clientA;User Id=sentinelUser;Password=sentinelPass;Application Name=sentinelApp";

    private const string Broken = "Server=example-host;Password=sentinelPass;sentinelKey=1";

    public static TheoryData<string, string?> Commands => new()
    {
        { "connections add new --profile companyA --env dev", Secret },
        { "connections add new --profile companyA --env dev", Broken },
        { "connections add new --profile companyA --env dev", Secret + new string('x', 3000) },
        { "connections add good --profile companyA --env dev", null },
        { "connections add good --profile companyA --env dev --replace --yes", Secret },
        { "connections add good --profile companyA --env dev --replace --yes", Broken },
        { "connections add bad --profile companyA --env dev --replace --yes", Secret },
        { "connections add " + Secret, null },
        { "connections add new --profile companyA --env dev --password sentinelPass", null },
        { "connections list --profile companyA", null },
        { "connections list --profile companyA --details", null },
        { "connections list --profile other", null },
        { "connections remove good --profile companyA --yes", null },
        { "connections remove bad --profile companyA --yes", null },
        { "connections remove missing --profile companyA --yes", null },
        { "profiles list", null },
        { "profiles remove companyA --yes", null },
        { "profiles remove other --yes", null },
        { "purge --yes", null },
    };

    [Theory]
    [MemberData(nameof(Commands))]
    public async Task No_command_prints_a_secret(string commandLine, string? typed)
    {
        var cli = new CliHarness();
        await cli.RunAsync("connections add good --profile companyA --env dev", c => c.Answer(Secret));
        AssertClean(cli.Console);
        cli.Store.AddRaw("DBRouter:companyA:bad", $$"""{"formatVersion":1,"engine":"sqlserver","environment":"dev","connectionString":"{{Broken}}"}""");
        cli.Store.AddRaw("DBRouter:companyA:worse", "{ sentinelPass");

        await cli.RunAsync(commandLine, c => _ = typed is null ? c : c.Answer(typed));

        Assert.NotEmpty(cli.Console.OutText + cli.Console.ErrorText);
        AssertClean(cli.Console);
    }

    [Fact]
    public async Task An_unexpected_error_shows_only_its_type()
    {
        var cli = new CliHarness();
        // No key is scripted, so the fake terminal throws an exception the commands do not expect.
        Assert.Equal(ExitCodes.Failed, await cli.RunAsync("connections add a --profile companyA --env dev"));
        Assert.EndsWith("Unexpected error (InvalidOperationException).\n", cli.Console.ErrorText, StringComparison.Ordinal);
    }

    private static void AssertClean(FakeConsole console) =>
        Assert.DoesNotContain("sentinel", console.OutText + console.ErrorText, StringComparison.OrdinalIgnoreCase);
}
