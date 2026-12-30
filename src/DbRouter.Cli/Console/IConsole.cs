namespace DbRouter.Cli.Console;

/// <summary>The terminal, behind an interface so tests can script it.</summary>
public interface IConsole
{
    /// <summary>What the user asked for.</summary>
    TextWriter Out { get; }

    /// <summary>Errors, warnings and prompts.</summary>
    TextWriter Error { get; }

    /// <summary>True when someone can answer prompts, that is, input is not redirected.</summary>
    bool IsInteractive { get; }

    /// <summary>Until disposed, Ctrl+C is read as a key instead of ending the program.</summary>
    IDisposable CaptureControlC();

    /// <summary>Whether <see cref="ReadKey"/> would answer at once.</summary>
    bool KeyAvailable { get; }

    /// <summary>Drops the keys typed so far.</summary>
    void DiscardPendingKeys();

    /// <summary>Reads one key without echo.</summary>
    ConsoleKeyInfo ReadKey();
}
