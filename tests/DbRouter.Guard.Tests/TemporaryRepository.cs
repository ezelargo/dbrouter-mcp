using System.Diagnostics;
using System.Text;

namespace DbRouter.Guard.Tests;

/// <summary>A real repository in a temporary folder, with its own private list and configuration.</summary>
internal sealed class TemporaryRepository : IDisposable
{
    public const string PrivateWord = "Zorblax";

    private readonly string _root = Directory.CreateTempSubdirectory("dbrouter-guard-test-").FullName;

    public TemporaryRepository()
    {
        Directory.CreateDirectory(Folder);
        Must("init", "-q", "-b", "main");
        Must("config", "user.name", "Test");
        Must("config", "user.email", "test@example.com");
        Must("config", "core.autocrlf", "false");
        WriteWords($"sources=none\n[manual]\n{PrivateWord}\n[ignored]\n[generated]\n");
        Write("README.md", "Hello\n");
        CommitAll("First");
        Write(Approvals.FileName, "value sentinel\n");
        CommitAll("Approve an example");
    }

    public string Folder => Path.Combine(_root, "repo");

    public string WordsFile => Path.Combine(_root, "words.txt");

    public Git Git => new(Folder);

    /// <summary>More variables for the programs that run here.</summary>
    public Dictionary<string, string> Variables { get; } = [];

    public void WriteWords(string text) => File.WriteAllText(WordsFile, text);

    public void Write(string path, string text) => Write(path, Encoding.UTF8.GetBytes(text));

    public void Write(string path, byte[] content)
    {
        var full = Path.Combine(Folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, content);
    }

    public string Must(params string[] arguments)
    {
        var (code, text) = Run("git", arguments);
        return code == 0 ? text.Trim() : throw new InvalidOperationException(text);
    }

    public (int Code, string Text) TryGit(params string[] arguments) => Run("git", arguments);

    public (int Code, string Text) Guard(params string[] arguments) =>
        Run("dotnet", [Path.Combine(AppContext.BaseDirectory, "dbrouter-guard.dll"), .. arguments]);

    /// <summary>Commits everything without any hook.</summary>
    public string CommitAll(string message = "Change")
    {
        Must("add", "-A");
        Must("commit", "-q", "--no-verify", "-m", message);
        return Must("rev-parse", "HEAD");
    }

    public Checks Checks(bool isPrivate = true) => new(Git, isPrivate ? PrivateWords.Load(WordsFile, []) : null);

    /// <summary>A second repository that receives the pushes.</summary>
    public string AddRemote(string name = "origin")
    {
        var remote = Path.Combine(_root, name + ".git");
        Must("init", "-q", "--bare", remote);
        Must("remote", "add", name, remote);
        return remote;
    }

    public void Dispose()
    {
        // Git marks its objects as read-only.
        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_root, recursive: true);
    }

    private (int Code, string Text) Run(string program, params string[] arguments)
    {
        var start = new ProcessStartInfo(program)
        {
            WorkingDirectory = Folder,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            Environment = { ["DBROUTER_PRIVATE_WORDS"] = WordsFile, ["CLAUDE_CONFIG_DIR"] = _root },
        };
        arguments.ToList().ForEach(start.ArgumentList.Add);
        foreach (var (name, value) in Variables)
        {
            start.Environment[name] = value;
        }

        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output + error.Result);
    }
}
