using System.Text;

namespace DbRouter.Cli.Console;

/// <summary>Reads one line key by key, so that Ctrl+C can cancel and the echo can be left out.</summary>
internal static class LineReader
{
    /// <summary>Null when cancelled with Ctrl+C.</summary>
    /// <param name="echoLimit">Characters shown at most, in case a secret is pasted in the wrong place.</param>
    public static string? Read(IConsole console, bool echo, int echoLimit = int.MaxValue)
    {
        using var capture = console.CaptureControlC();
        var text = new StringBuilder();
        while (true)
        {
            var key = console.ReadKey();
            if (key.Key == ConsoleKey.C && key.Modifiers.HasFlag(ConsoleModifiers.Control))
            {
                console.Error.WriteLine();
                return null;
            }

            switch (key.Key)
            {
                case ConsoleKey.Enter:
                    console.Error.WriteLine();
                    return text.ToString();

                case ConsoleKey.Backspace:
                    if (text.Length > 0)
                    {
                        if (echo && text.Length <= echoLimit)
                        {
                            console.Error.Write("\b \b");
                        }

                        text.Length--;
                    }

                    break;

                default:
                    if (!char.IsControl(key.KeyChar))
                    {
                        text.Append(key.KeyChar);
                        if (echo && text.Length <= echoLimit)
                        {
                            console.Error.Write(key.KeyChar);
                        }
                    }

                    break;
            }
        }
    }
}
