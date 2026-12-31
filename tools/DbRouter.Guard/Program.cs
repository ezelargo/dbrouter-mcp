using System.Text;

namespace DbRouter.Guard;

/// <summary>Refuses to publish sensitive data. See SECURITY.md.</summary>
internal static class Program
{
    private const string Usage =
        "Commands: activate, verify, words refresh, words init, ci <base> <head>. The hooks use pre-commit, commit-msg and pre-push.";

    public static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        try
        {
            return Run(args);
        }
        catch (GuardException error)
        {
            return Refuse($"The guard could not check, so nothing goes on. {error.Message}");
        }
        catch (Exception error)
        {
            // Only the type: the message could have a private value.
            return Refuse($"The guard could not check, so nothing goes on. Unexpected error ({error.GetType().Name}).");
        }
    }

    private static int Run(string[] args)
    {
        var git = new Git(Directory.GetCurrentDirectory());
        git = new Git(git.TryRead("rev-parse", "--show-toplevel")?.Trim() ?? throw new GuardException("This is not a git repository."));
        var path = PrivateWords.DefaultPath();
        switch (args)
        {
            case ["pre-commit" or "pre-merge-commit"]:
                return Check(Local(), c => c.Commit());

            case ["commit-msg", var file]:
                return Check(Local(), c => c.Message(File.ReadAllText(Path.GetFullPath(file, Directory.GetCurrentDirectory()))));

            case ["pre-push", var remote, ..]:
                var updates = new StreamReader(Console.OpenStandardInput()).ReadToEnd();
                return Check(Local(), c => c.Push(remote, updates));

            case ["ci", var before, var head]:
                var names = new[] { "GITHUB_REF_NAME", "GITHUB_HEAD_REF" }
                    .Select(Environment.GetEnvironmentVariable).Where(n => !string.IsNullOrEmpty(n));
                return Check(new Checks(git, null), c => c.Range(before, head, names!));

            case ["activate"]:
                new Installation(git).Activate();
                Console.WriteLine("Activated in this copy of the repository. Now run: verify");
                return 0;

            case ["verify"]:
                PrivateWords.Load(path, ListSource.FromClaude());
                if (new Installation(git).Verify() is { } problem)
                {
                    return Refuse("The guard is NOT active: " + problem);
                }

                Console.WriteLine("The guard is active: an invented password was refused by commit and push.");
                return 0;

            case ["words", "init"]:
                Console.WriteLine(PrivateWords.Create(path, ListSource.FromClaude())
                    ? $"Empty private list created: {path}"
                    : $"There is already a private list: {path}");
                return 0;

            case ["words", "refresh"]:
                Report(git, PrivateWords.Refresh(path, ListSource.FromClaude()), path);
                return 0;

            default:
                return Refuse(Usage);
        }

        Checks Local() => new(git, PrivateWords.Load(path, ListSource.FromClaude()));
    }

    private static int Check(Checks checks, Action<Checks> check)
    {
        check(checks);
        if (checks.Findings.Count == 0)
        {
            return 0;
        }

        var text = new StringBuilder("Refused: this could publish sensitive data. The values are not shown.\n");
        foreach (var finding in checks.Findings.Take(20))
        {
            text.Append("  ").Append(finding).Append('\n');
        }

        if (checks.Findings.Count > 20)
        {
            text.Append($"  and {checks.Findings.Count - 20} more\n");
        }

        return Refuse(text.Append("See SECURITY.md. If the value is real and was already pushed, change it at its source first.").ToString());
    }

    /// <summary>Says which files already have a word of the list, but not which word.</summary>
    private static void Report(Git git, PrivateWords words, string path)
    {
        Console.WriteLine($"The private list has {words.Words.Count()} words: {path}");
        var matches = new List<string>();
        foreach (var file in git.Read("ls-files", "-z").Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var full = Path.Combine(git.Folder, file);
            if (!words.IsMatch(file) && File.Exists(full) && TextDecoder.Decode(File.ReadAllBytes(full)) is { } text)
            {
                matches.AddRange(text.Split('\n').Select((l, i) => (l, i)).Where(x => words.IsMatch(x.l)).Select(x => $"{file}:{x.i + 1}"));
            }
        }

        if (matches.Count > 0)
        {
            Console.WriteLine($"{matches.Count} lines of the repository already have one. If it is a normal word, move it to [ignored]:");
            matches.Take(20).ToList().ForEach(m => Console.WriteLine("  " + m));
        }
    }

    private static int Refuse(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }
}
