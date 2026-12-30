namespace DbRouter.Cli.Console;

/// <summary>Asks for a secret. Nothing is echoed, not even its length.</summary>
public static class HiddenPrompt
{
    /// <summary>Null when cancelled with Ctrl+C.</summary>
    public static string? Ask(IConsole console, string label)
    {
        console.Error.Write($"{label} ");
        return LineReader.Read(console, echo: false);
    }
}
