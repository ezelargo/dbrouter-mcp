using DbRouter.Cli.Console;

namespace DbRouter.TestSupport;

/// <summary>A terminal with scripted keys and captured output.</summary>
public sealed class FakeConsole : IConsole
{
    private readonly Queue<ConsoleKeyInfo> _keys = new();
    private readonly StringWriter _out = new() { NewLine = "\n" };
    private readonly StringWriter _error = new() { NewLine = "\n" };

    public TextWriter Out => _out;

    public TextWriter Error => _error;

    public bool IsInteractive { get; set; } = true;

    public string OutText => _out.ToString();

    public string ErrorText => _error.ToString();

    public int PendingKeys => _keys.Count;

    /// <summary>Types text; '\b' is Backspace.</summary>
    public FakeConsole Type(string text)
    {
        foreach (var c in text)
        {
            _keys.Enqueue(new ConsoleKeyInfo(c, c == '\b' ? ConsoleKey.Backspace : ConsoleKey.None, false, false, false));
        }

        return this;
    }

    public FakeConsole Answer(string text)
    {
        Type(text);
        _keys.Enqueue(new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false));
        return this;
    }

    public FakeConsole ControlC()
    {
        _keys.Enqueue(new ConsoleKeyInfo('\u0003', ConsoleKey.C, false, false, control: true));
        return this;
    }

    public IDisposable CaptureControlC() => new StringReader("");

    public ConsoleKeyInfo ReadKey() =>
        _keys.TryDequeue(out var key) ? key : throw new InvalidOperationException("The test scripted no more keys.");
}
