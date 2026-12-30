namespace DbRouter.Cli.Tests;

public class ConnectionsAddCommandTests
{
    private const string Add = "connections add clientA_dev --profile companyA --env dev";
    private const string Target = "DBRouter:companyA:clientA_dev";

    private readonly CliHarness _cli = new();

    private Task<int> AddAsync(string commandLine = Add, string secret = CliHarness.Secret) =>
        _cli.RunAsync(commandLine, c => c.Answer(secret));

    private void AssertNoSecretShown() =>
        Assert.DoesNotContain("sentinel", _cli.Console.OutText + _cli.Console.ErrorText, StringComparison.Ordinal);

    [Fact]
    public async Task First_connection_creates_the_profile_and_is_read_only()
    {
        Assert.Equal(ExitCodes.Success, await AddAsync(Add + " --tenant clientA"));

        Assert.Equal(
            "Saved connection 'clientA_dev' in profile 'companyA' (tenant clientA, sqlserver, dev, read-only).\n",
            _cli.Console.OutText);
        Assert.Equal([Target], _cli.Store.Targets);
        Assert.Contains("\"readOnly\":true", _cli.Store.ContentOf(Target), StringComparison.Ordinal);
        Assert.Contains("sentinel-pass", _cli.Store.ContentOf(Target), StringComparison.Ordinal);
        AssertNoSecretShown();
    }

    [Fact]
    public async Task Tenant_is_optional_and_writable_is_explicit()
    {
        Assert.Equal(ExitCodes.Success, await AddAsync(Add + " --writable --engine sqlserver"));
        Assert.Contains("(no tenant, sqlserver, dev, read-write)", _cli.Console.OutText, StringComparison.Ordinal);
        Assert.Contains("\"readOnly\":false", _cli.Store.ContentOf(Target), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Existing_profile_keeps_its_casing()
    {
        await AddAsync();
        await AddAsync("connections add clientB_dev --profile COMPANYa --env dev");
        Assert.Contains("DBRouter:companyA:clientB_dev", _cli.Store.Targets);
    }

    [Fact]
    public async Task Duplicate_in_another_casing_fails_and_suggests_replace()
    {
        await AddAsync();
        var before = _cli.Store.ContentOf(Target);

        Assert.Equal(ExitCodes.Failed, await _cli.RunAsync("connections add CLIENTA_DEV --profile companyA --env test"));
        Assert.Contains("--replace", _cli.Console.ErrorText, StringComparison.Ordinal);
        Assert.Equal(before, _cli.Store.ContentOf(Target));
    }

    [Fact]
    public async Task Declined_replace_changes_nothing()
    {
        await AddAsync();
        var before = _cli.Store.ContentOf(Target);

        Assert.Equal(ExitCodes.Cancelled, await _cli.RunAsync(Add + " --writable --replace", c => c.Answer("n")));
        Assert.Contains("(no tenant, sqlserver, dev, read-only) will be replaced", _cli.Console.ErrorText, StringComparison.Ordinal);
        Assert.Equal(before, _cli.Store.ContentOf(Target));
        AssertNoSecretShown();
    }

    [Theory]
    [InlineData(" --replace", "y")]
    [InlineData(" --replace --yes", null)]
    public async Task Confirmed_replace_overwrites_and_keeps_the_name(string options, string? answer)
    {
        await AddAsync();
        var exitCode = await _cli.RunAsync(
            "connections add CLIENTA_DEV --profile companyA --env test" + options,
            c => (answer is null ? c : c.Answer(answer)).Answer("Server=other-host"));

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal([Target], _cli.Store.Targets);
        Assert.Contains("other-host", _cli.Store.ContentOf(Target), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_invalid_entry_can_be_replaced()
    {
        _cli.Store.AddRaw(Target, "sentinel");
        Assert.Equal(ExitCodes.Success, await AddAsync(Add + " --replace --yes"));
        AssertNoSecretShown();
    }

    [Fact]
    public async Task Redirected_input_is_refused()
    {
        Assert.Equal(ExitCodes.InvalidUsage, await _cli.RunAsync(Add, c => c.IsInteractive = false));
        Assert.Empty(_cli.Store.Targets);
    }

    [Theory]
    [InlineData("sentinel", "could not be read")]
    [InlineData("Database=sentinel", "does not name a server")]
    [InlineData("", "does not name a server")]
    public async Task Invalid_connection_string_is_rejected_with_a_fixed_message(string secret, string message)
    {
        Assert.Equal(ExitCodes.Failed, await AddAsync(secret: secret));
        Assert.Contains(message, _cli.Console.ErrorText, StringComparison.Ordinal);
        Assert.Empty(_cli.Store.Targets);
        AssertNoSecretShown();
    }

    [Fact]
    public async Task Too_long_connection_string_is_rejected()
    {
        Assert.Equal(ExitCodes.Failed, await AddAsync(secret: "Server=example-host;Password=" + new string('x', 2560)));
        Assert.Contains("too long", _cli.Console.ErrorText, StringComparison.Ordinal);
        Assert.Empty(_cli.Store.Targets);
    }

    [Theory]
    [InlineData("connections add clientA_dev --profile companyA")]
    [InlineData("connections add clientA_dev --env dev")]
    [InlineData("connections add --profile companyA --env dev")]
    [InlineData("connections add a:sentinel --profile companyA --env dev")]
    [InlineData("connections add a --profile sentinel. --env dev")]
    [InlineData("connections add a --profile companyA --env sentinel.")]
    [InlineData("connections add a --profile companyA --env dev --tenant sentinel.")]
    [InlineData("connections add a --profile companyA --env dev --engine sentinel")]
    [InlineData("connections add a --profile companyA --env dev Password=sentinel")]
    [InlineData("connections add a --profile companyA --env dev --writable=sentinel")]
    public async Task Invalid_usage_never_prompts_nor_quotes_the_input(string commandLine)
    {
        Assert.Equal(ExitCodes.InvalidUsage, await _cli.RunAsync(commandLine));
        Assert.NotEmpty(_cli.Console.ErrorText);
        Assert.Empty(_cli.Store.Targets);
        AssertNoSecretShown();
    }

    [Fact]
    public async Task Control_c_writes_nothing()
    {
        Assert.Equal(ExitCodes.Cancelled, await _cli.RunAsync(Add, c => c.Type("Server=sentinel").ControlC()));
        Assert.Empty(_cli.Store.Targets);
        AssertNoSecretShown();
    }

    [Fact]
    public async Task Store_failure_is_reported()
    {
        _cli.Store.Failure = "Could not read the store.";
        Assert.Equal(ExitCodes.Failed, await _cli.RunAsync(Add));
        Assert.Equal("Could not read the store.\n", _cli.Console.ErrorText);
    }

    [Fact]
    public async Task Fails_outside_windows()
    {
        _cli.IsWindows = false;
        Assert.Equal(ExitCodes.Failed, await _cli.RunAsync(Add));
        Assert.Equal(CliApp.NotWindows + "\n", _cli.Console.ErrorText);
    }
}
