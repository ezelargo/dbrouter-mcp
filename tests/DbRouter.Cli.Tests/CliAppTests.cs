namespace DbRouter.Cli.Tests;

public class CliAppTests
{
    private readonly CliHarness _cli = new();

    [Fact]
    public async Task Help_works()
    {
        Assert.Equal(ExitCodes.Success, await _cli.RunAsync("--help"));
        Assert.NotEmpty(_cli.Console.OutText);
    }

    [Fact]
    public async Task Unknown_input_is_invalid_usage_and_is_never_quoted()
    {
        Assert.Equal(ExitCodes.InvalidUsage, await _cli.RunAsync([CliHarness.Secret]));
        Assert.DoesNotContain("sentinel", _cli.Console.OutText + _cli.Console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_argument_never_reads_a_file()
    {
        var file = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(file, "--help", TestContext.Current.CancellationToken);
            Assert.Equal(ExitCodes.InvalidUsage, await _cli.RunAsync(["@" + file]));
        }
        finally
        {
            File.Delete(file);
        }
    }
}
