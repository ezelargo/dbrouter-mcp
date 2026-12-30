using System.Collections.Concurrent;
using DbRouter.Cli.Console;

namespace DbRouter.TestSupport;

/// <summary>A terminal with scripted keys and captured output.</summary>
public sealed class FakeConsole : IConsole
{
    private readonly ConcurrentQueue<ConsoleKeyInfo> _keys = new();
    private int _early;
    private readonly StringWriter _out = new() { NewLine = "\n" };
    private readonly StringWriter _error = new() { NewLine = "\n" };

    public TextWriter Out => _out;

    public FakeConsole() => Error = TextWriter.Synchronized(_error);

    public TextWriter Error { get; }

    public bool IsInteractive { get; set; } = true;

    public string OutText => _out.ToString();

    /// <summary>Safe to read while the program writes.</summary>
    public string ErrorText
    {
        get
        {
            // The synchronized writer locks itself.
            lock (Error)
            {
                return _error.ToString();
            }
        }
    }

    public int PendingKeys => _keys.Count;

    public bool KeyAvailable => _keys.Count > 0;

    /// <summary>Marks what was typed so far as typed before the program was ready to read it.</summary>
    public FakeConsole BeforeReady()
    {
        _early = _keys.Count;
        return this;
    }

    public void DiscardPendingKeys()
    {
        for (; _early > 0; _early--)
        {
            _keys.TryDequeue(out _);
        }
    }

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
