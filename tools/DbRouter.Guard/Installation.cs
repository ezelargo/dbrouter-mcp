using System.Text;

namespace DbRouter.Guard;

/// <summary>Puts the guard in the git folder of a copy of the repository, and proves that it works.</summary>
internal sealed class Installation(Git git)
{
    private const string Mark = "# dbrouter-guard";
    private const string ProgramFolder = "dbrouter-guard";

    public static readonly IReadOnlyList<string> Hooks = ["pre-commit", "pre-merge-commit", "commit-msg", "pre-push"];

    private string Common => Full(git.Read("rev-parse", "--git-common-dir").Trim());

    // The folder git really uses, which a setting can move.
    private string HooksInUse => Full(git.Read("rev-parse", "--git-path", "hooks").Trim());

    private string OwnHooks => Path.Combine(Common, "hooks");

    public void Activate()
    {
        if (!IsSame(HooksInUse, OwnHooks))
        {
            throw new GuardException("core.hooksPath sends the hooks to another folder. Remove that setting for this repository first.");
        }

        foreach (var hook in Hooks.Select(h => Path.Combine(OwnHooks, h)).Where(File.Exists))
        {
            if (!File.ReadAllText(hook).Contains(Mark, StringComparison.Ordinal))
            {
                throw new GuardException($"There is already another {Path.GetFileName(hook)} hook. Remove or join it by hand first.");
            }
        }

        var target = Path.Combine(Common, ProgramFolder);
        Directory.CreateDirectory(target);
        foreach (var file in Program())
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        }

        Directory.CreateDirectory(OwnHooks);
        foreach (var hook in Hooks)
        {
            var path = Path.Combine(OwnHooks, hook);
            File.WriteAllText(path, Script(hook));
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, (UnixFileMode)Convert.ToInt32("755", 8));
            }
        }
    }

    /// <summary>What is wrong, or nothing if a password is really refused by a commit, a message and a push.</summary>
    public string? Verify()
    {
        if (!IsSame(HooksInUse, OwnHooks))
        {
            return "core.hooksPath sends the hooks to another folder.";
        }

        if (Hooks.Any(h => !File.Exists(Path.Combine(OwnHooks, h)) || File.ReadAllText(Path.Combine(OwnHooks, h)) != Script(h)))
        {
            return "a hook is missing or was changed. Run: activate";
        }

        if (Program().Any(f => !IsSameFile(f, Path.Combine(Common, ProgramFolder, Path.GetFileName(f)))))
        {
            return "the installed guard is not the one of this version. Run: activate";
        }

        var folder = Directory.CreateTempSubdirectory("dbrouter-guard-").FullName;
        try
        {
            return Try(folder);
        }
        finally
        {
            // Git marks its objects as read-only, and Windows does not delete those.
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(folder, recursive: true);
        }
    }

    // Everything goes to a temporary index and object folder, so the repository does not change.
    private string? Try(string folder)
    {
        var objects = Full(git.Read("rev-parse", "--git-path", "objects").Trim());
        var trial = git.With(new Dictionary<string, string>
        {
            ["GIT_INDEX_FILE"] = Path.Combine(folder, "index"),
            ["GIT_OBJECT_DIRECTORY"] = Directory.CreateDirectory(Path.Combine(folder, "objects")).FullName,
            ["GIT_ALTERNATE_OBJECT_DIRECTORIES"] = objects,
        });
        var message = Path.Combine(folder, "message");
        var updates = Path.Combine(folder, "updates");
        var head = trial.Read("rev-parse", "HEAD").Trim();
        var bad = Encoding.UTF8.GetBytes("pass" + "word = \"not-a-real-value\"\n");

        trial.Read("read-tree", "HEAD");
        File.WriteAllText(message, "Test\n");
        File.WriteAllText(updates, $"refs/heads/test {head} refs/heads/test {new string('0', head.Length)}\n");
        if (Run("pre-commit") is { } commitError)
        {
            return "the commit hook refuses a commit without changes: " + commitError;
        }

        if (Run("pre-merge-commit") is { } mergeError)
        {
            return "the merge hook refuses a commit without changes: " + mergeError;
        }

        if (Run("commit-msg", message) is { } messageError)
        {
            return "the message hook refuses a normal message: " + messageError;
        }

        if (RunPush() is { } pushError)
        {
            return "the push hook refuses what is already committed: " + pushError;
        }

        var (_, id, _) = trial.Run(bad, "hash-object", "-w", "--stdin");
        trial.Read("update-index", "--add", "--cacheinfo", $"100644,{Encoding.ASCII.GetString(id).Trim()},guard-test.txt");
        var tree = trial.Read("write-tree").Trim();
        var commit = trial.Read("-c", "commit.gpgSign=false", "commit-tree", tree, "-p", head, "-m", "Test").Trim();
        File.WriteAllBytes(message, bad);
        File.WriteAllText(updates, $"refs/heads/test {commit} refs/heads/test {new string('0', head.Length)}\n");
        return Run("pre-commit") is null ? "the commit hook let an invented password pass."
            : Run("pre-merge-commit") is null ? "the merge hook let an invented password pass."
            : Run("commit-msg", message) is null ? "the message hook let an invented password pass."
            : RunPush() is null ? "the push hook let an invented password pass."
            : null;

        string? Run(string hook, params string[] arguments) => Result(trial.Run(null, ["hook", "run", hook, "--", .. arguments]));

        string? RunPush() => Result(trial.Run(null, "hook", "run", $"--to-stdin={updates}", "pre-push", "--", "origin", "origin"));

        static string? Result((int Code, byte[] Output, string Error) run) =>
            run.Code == 0 ? null : (run.Error + Encoding.UTF8.GetString(run.Output)).Trim() is { Length: > 0 } text ? text : "no reason given";
    }

    private static string Script(string hook) =>
        $"#!/bin/sh\n{Mark}\nexec dotnet \"$(git rev-parse --git-common-dir)/{ProgramFolder}/dbrouter-guard.dll\" {hook} \"$@\"\n";

    private static IEnumerable<string> Program() =>
        new[] { "dbrouter-guard.dll", "dbrouter-guard.runtimeconfig.json", "dbrouter-guard.deps.json" }
            .Select(f => Path.Combine(AppContext.BaseDirectory, f));

    private static bool IsSameFile(string file, string other) =>
        File.Exists(other) && File.ReadAllBytes(file).AsSpan().SequenceEqual(File.ReadAllBytes(other));

    private static bool IsSame(string folder, string other) => string.Equals(
        Path.TrimEndingDirectorySeparator(folder), Path.TrimEndingDirectorySeparator(other),
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private string Full(string path) => Path.GetFullPath(path, git.Folder);
}
