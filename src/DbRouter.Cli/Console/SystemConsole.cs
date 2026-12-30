namespace DbRouter.Cli.Console;

using Console = System.Console;

/// <summary>The real terminal.</summary>
public sealed class SystemConsole : IConsole
{
    public TextWriter Out => Console.Out;

    public TextWriter Error => Console.Error;

    public bool IsInteractive => !Console.IsInputRedirected;

    public IDisposable CaptureControlC() => new ControlCCapture();

    public bool KeyAvailable => Console.KeyAvailable;

    public void DiscardPendingKeys()
    {
        while (Console.KeyAvailable)
        {
            Console.ReadKey(intercept: true);
        }
    }

    public ConsoleKeyInfo ReadKey() => Console.ReadKey(intercept: true);

    private sealed class ControlCCapture : IDisposable
    {
        private readonly bool _previous = Console.TreatControlCAsInput;

        public ControlCCapture() => Console.TreatControlCAsInput = true;

        public void Dispose() => Console.TreatControlCAsInput = _previous;
    }
}
