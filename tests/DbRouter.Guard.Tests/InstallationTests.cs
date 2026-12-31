namespace DbRouter.Guard.Tests;

/// <summary>The real hooks, run by the real git.</summary>
public sealed class InstallationTests : IDisposable
{
    private static readonly string Bad = RulesTests.Join("pass~word = \"hunter2\"\n");

    private readonly TemporaryRepository _repository = new();

    public void Dispose() => _repository.Dispose();

    private void Activate()
    {
        Assert.Equal(0, _repository.Guard("activate").Code);
        var (code, text) = _repository.Guard("verify");
        Assert.True(code == 0, text);
    }

    private void IsNotActive(string reason)
    {
        var (code, text) = _repository.Guard("verify");
        Assert.Equal(1, code);
        Assert.Contains(reason, text, StringComparison.Ordinal);
    }

    private string Refused(params string[] arguments)
    {
        var (code, text) = _repository.TryGit(arguments);
        Assert.True(code != 0, "It was not refused.");
        Assert.Contains("Refused", text, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", text, StringComparison.Ordinal);
        return text;
    }

    [Fact]
    public void Commit_message_and_push_are_refused()
    {
        _repository.AddRemote();
        Activate();
        _repository.Write("a.cs", Bad);
        _repository.Must("add", "-A");
        Assert.Contains("a.cs:1: password", Refused("commit", "-m", "x"), StringComparison.Ordinal);

        _repository.Must("commit", "-q", "--no-verify", "-m", "x");
        Refused("push", "origin", "main");
        Assert.Equal("", _repository.Must("ls-remote", "origin"));

        _repository.Must("reset", "-q", "--hard", "HEAD~1");
        _repository.Write("b.cs", "fine\n");
        _repository.Must("add", "-A");
        Refused("commit", "-m", Bad);
        _repository.Must("commit", "-q", "-m", "Fine");
        _repository.Must("push", "-q", "origin", "main");
        Assert.NotEqual("", _repository.Must("ls-remote", "origin"));
    }

    [Fact]
    public void Verify_changes_nothing()
    {
        Activate();
        Assert.Equal("", _repository.Must("status", "--porcelain"));
        Assert.DoesNotContain("dangling", _repository.Must("fsck", "--dangling"), StringComparison.Ordinal);
    }

    [Fact]
    public void Verify_notices_what_is_wrong()
    {
        IsNotActive("a hook is missing");
        Activate();

        var hook = Path.Combine(_repository.Folder, ".git", "hooks", "pre-push");
        File.AppendAllText(hook, "exit 0\n");
        IsNotActive("a hook is missing or was changed");
        Activate();

        File.AppendAllText(Path.Combine(_repository.Folder, ".git", "dbrouter-guard", "dbrouter-guard.deps.json"), " ");
        IsNotActive("not the one of this version");
        Activate();

        _repository.Must("config", "core.hooksPath", ".other");
        IsNotActive("core.hooksPath");
        Assert.Equal(1, _repository.Guard("activate").Code);
    }

    [Fact]
    public void Without_the_list_or_the_program_nothing_is_committed()
    {
        Activate();
        _repository.Write("b.cs", "fine\n");
        _repository.Must("add", "-A");
        File.Delete(_repository.WordsFile);
        IsNotActive("no private list");
        Assert.NotEqual(0, _repository.TryGit("commit", "-m", "x").Code);
        Assert.False(File.Exists(_repository.WordsFile));

        Assert.Equal(0, _repository.Guard("words", "init").Code);
        File.Delete(Path.Combine(_repository.Folder, ".git", "dbrouter-guard", "dbrouter-guard.dll"));
        Assert.NotEqual(0, _repository.TryGit("commit", "-m", "x").Code);
    }

    [Fact]
    public void The_hook_of_somebody_else_is_kept()
    {
        var hook = Path.Combine(_repository.Folder, ".git", "hooks", "pre-commit");
        Directory.CreateDirectory(Path.GetDirectoryName(hook)!);
        File.WriteAllText(hook, "#!/bin/sh\nexit 0\n");
        Assert.Equal(1, _repository.Guard("activate").Code);
        Assert.DoesNotContain("guard", File.ReadAllText(hook), StringComparison.Ordinal);
    }

    [Fact]
    public void Uses_the_folders_of_the_variables_when_another_user_runs_it()
    {
        var home = Directory.CreateDirectory(Path.Combine(_repository.Folder, "..", "home")).FullName;
        var words = Path.Combine(home, "local", "dbrouter", "private-words.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(words)!);
        File.Copy(_repository.WordsFile, words);
        _repository.Variables["DBROUTER_PRIVATE_WORDS"] = "";
        _repository.Variables["CLAUDE_CONFIG_DIR"] = "";
        _repository.Variables["LOCALAPPDATA"] = Path.Combine(home, "local");
        _repository.Variables["USERPROFILE"] = home;
        Activate();

        File.WriteAllText(
            Path.Combine(home, ".claude.json"),
            "{\"mcpServers\":{\"a\":{\"command\":\"dbrouter\",\"args\":[\"serve\",\"--store\",\"aws\",\"--profile\",\"companyA\"]}}}");
        IsNotActive("out of date");
    }

    [Fact]
    public void Works_in_a_worktree()
    {
        Activate();
        var folder = Path.Combine(_repository.Folder, "..", "tree");
        _repository.Must("worktree", "add", "-q", folder, "-b", "tree");
        File.WriteAllText(Path.Combine(folder, "a.cs"), Bad);
        _repository.Must("-C", folder, "add", "-A");
        Refused("-C", folder, "commit", "-m", "x");
    }

    [Fact]
    public void Reports_lines_with_a_private_word_without_the_word()
    {
        _repository.Write("a.md", "one\nZorblax\n");
        _repository.CommitAll();
        var (code, text) = _repository.Guard("words", "refresh");
        Assert.Equal(0, code);
        Assert.Contains("a.md:2", text, StringComparison.Ordinal);
        Assert.DoesNotContain("zorblax", text, StringComparison.OrdinalIgnoreCase);
    }
}
