using DbRouter.Cli.Console;
using DbRouter.TestSupport;

namespace DbRouter.Cli.Tests;

public class PromptTests
{
    private readonly FakeConsole _console = new();

    [Fact]
    public void Hidden_prompt_echoes_nothing()
    {
        _console.Answer("sentinel;á\"");
        Assert.Equal("sentinel;á\"", HiddenPrompt.Ask(_console, "Connection string:"));
        Assert.Equal("Connection string: \n", _console.ErrorText);
        Assert.Empty(_console.OutText);
    }

    [Theory]
    [InlineData("abc\b\bx", "ax")]
    [InlineData("\b\ba", "a")]
    [InlineData("a\tb\0", "ab")]
    public void Handles_backspace_and_ignores_control_characters(string typed, string expected)
    {
        _console.Answer(typed);
        Assert.Equal(expected, HiddenPrompt.Ask(_console, "?"));
    }

    [Fact]
    public void Control_c_cancels_the_hidden_prompt()
    {
        _console.Type("sentinel").ControlC();
        Assert.Null(HiddenPrompt.Ask(_console, "?"));
        Assert.DoesNotContain("sentinel", _console.ErrorText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("y")]
    [InlineData("Y")]
    [InlineData("yes")]
    [InlineData(" YES ")]
    public void Yes_confirms(string answer)
    {
        _console.Answer(answer);
        Assert.Null(Confirmation.Ask(_console, "Remove?", alreadyConfirmed: false));
        Assert.StartsWith("Remove? [y/N] ", _console.ErrorText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("n")]
    [InlineData("yep")]
    [InlineData("s")]
    public void Anything_else_declines(string answer)
    {
        _console.Answer(answer);
        Assert.Equal(ExitCodes.Cancelled, Confirmation.Ask(_console, "Remove?", alreadyConfirmed: false));
    }

    [Fact]
    public void A_long_answer_is_shown_only_in_part()
    {
        _console.Answer("abcd\b\b\byes");
        Assert.Equal("ayes", LineReader.Read(_console, echo: true, echoLimit: 3));
        Assert.Equal("abc\b \b\b \bye\n", _console.ErrorText);
    }

    [Fact]
    public void Control_c_declines()
    {
        _console.Type("y").ControlC();
        Assert.Equal(ExitCodes.Cancelled, Confirmation.Ask(_console, "Remove?", alreadyConfirmed: false));
    }

    [Fact]
    public void Without_a_terminal_only_an_advance_confirmation_works()
    {
        _console.IsInteractive = false;
        Assert.Equal(ExitCodes.InvalidUsage, Confirmation.Ask(_console, "Remove?", alreadyConfirmed: false));
        Assert.Null(Confirmation.Ask(_console, "Remove?", alreadyConfirmed: true));
    }
}
