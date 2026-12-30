namespace DbRouter.Cli.Console;

/// <summary>The yes or no question asked before replacing or deleting anything.</summary>
public static class Confirmation
{
    /// <summary>Null when confirmed; otherwise the exit code to end with.</summary>
    public static int? Ask(IConsole console, string question, bool alreadyConfirmed)
    {
        if (alreadyConfirmed)
        {
            return null;
        }

        if (!console.IsInteractive)
        {
            console.Error.WriteLine("There is no terminal to ask for confirmation. Use --yes to confirm in advance.");
            return ExitCodes.InvalidUsage;
        }

        console.Error.Write($"{question} [y/N] ");
        var answer = LineReader.Read(console, echo: true)?.Trim();
        if (string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase)
            || string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        console.Error.WriteLine("Cancelled. Nothing was changed.");
        return ExitCodes.Cancelled;
    }
}
