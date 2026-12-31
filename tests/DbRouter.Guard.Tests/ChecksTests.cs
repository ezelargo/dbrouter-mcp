using System.Text;

namespace DbRouter.Guard.Tests;

public sealed class ChecksTests : IDisposable
{
    private static readonly string Bad = RulesTests.Join("pass~word = \"hunter2\"");

    private readonly TemporaryRepository _repository = new();

    public void Dispose() => _repository.Dispose();

    private IReadOnlyList<Finding> Staged()
    {
        _repository.Must("add", "-A");
        var checks = _repository.Checks();
        checks.Commit();
        Assert.DoesNotContain(checks.Findings, f => Leaks(f.ToString()));
        return checks.Findings;
    }

    private IReadOnlyList<Finding> Pushed(string updates, string remote = "origin")
    {
        var checks = _repository.Checks();
        checks.Push(remote, updates);
        Assert.DoesNotContain(checks.Findings, f => Leaks(f.ToString()));
        return checks.Findings;
    }

    private static bool Leaks(string text) =>
        text.Contains("hunter2", StringComparison.OrdinalIgnoreCase)
        || text.Contains(TemporaryRepository.PrivateWord, StringComparison.OrdinalIgnoreCase);

    private static string New(string id, string name = "refs/heads/main") => $"{name} {id} {name} {new string('0', 40)}\n";

    [Fact]
    public void Says_where_a_new_value_is()
    {
        _repository.Write("a.cs", $"one\n{Bad}\n");
        var finding = Assert.Single(Staged());
        Assert.Equal(("a.cs", 2, Rules.Password), (finding.Where, finding.Line, finding.Kind));
    }

    [Fact]
    public void Accepts_normal_work_and_approved_examples()
    {
        _repository.Write("a.cs", RulesTests.Join("Pass~word=sentinel\n"));
        Assert.Empty(Staged());
    }

    [Fact]
    public void Only_new_lines_count()
    {
        _repository.Write("a.cs", Bad + "\r\n");
        _repository.CommitAll();
        _repository.Write("a.cs", $"// new\n{Bad}\n");
        Assert.Empty(Staged());
    }

    [Theory]
    [InlineData("zorblax_prod", true)]
    [InlineData("ZORBLAX-dev", true)]
    [InlineData("the.Zorblax/x", true)]
    [InlineData("Zorblaxian", false)]
    [InlineData("myZorblax", false)]
    [InlineData("Zorblax2", false)]
    public void Private_words_match_whole(string text, bool isRefused)
    {
        _repository.Write("a.md", text);
        Assert.Equal(isRefused ? [Rules.PrivateWord] : [], Staged().Select(f => f.Kind));
    }

    [Fact]
    public void A_private_file_name_is_not_shown()
    {
        _repository.Write("docs/zorblax_dev.md", Bad);
        var findings = Staged();
        Assert.Equal([Rules.PrivateWord, Rules.Password], findings.Select(f => f.Kind));
    }

    [Fact]
    public void Reads_every_kind_of_text()
    {
        _repository.Write("a.txt", [.. Encoding.Unicode.Preamble, .. Encoding.Unicode.GetBytes(Bad)]);
        _repository.Write("b.txt", [.. Encoding.BigEndianUnicode.Preamble, .. Encoding.BigEndianUnicode.GetBytes(Bad)]);
        _repository.Write("c.txt", Encoding.Unicode.GetBytes(Bad));
        _repository.Write("d.txt", Encoding.Latin1.GetBytes("ñ " + Bad));
        _repository.Write("e.txt", [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(Bad)]);
        Assert.Equal(5, Staged().Count(f => f.Kind == Rules.Password));
    }

    [Fact]
    public void Settings_of_git_do_not_hide_content()
    {
        _repository.Write(".gitattributes", "*.cs binary -diff\n");
        _repository.Write("a.cs", Bad);
        Assert.Equal([Rules.Password], Staged().Select(f => f.Kind));
    }

    [Fact]
    public void A_file_that_is_not_text_needs_a_previous_approval()
    {
        _repository.Write("a.zip", [0x50, 0x4B, 3, 4, 0, 0, 0, 1, 2]);
        var id = _repository.Must("hash-object", "a.zip");
        Assert.Contains(id, Assert.Single(Staged()).Fix, StringComparison.Ordinal);

        _repository.Must("rm", "-q", "--cached", "a.zip");
        File.Move(Path.Combine(_repository.Folder, "a.zip"), Path.Combine(_repository.Folder, "..", "a.zip"));
        _repository.Write(Approvals.FileName, $"file {id}\n");
        Assert.Empty(Staged());
        _repository.CommitAll();
        File.Move(Path.Combine(_repository.Folder, "..", "a.zip"), Path.Combine(_repository.Folder, "a.zip"));
        Assert.Empty(Staged());
    }

    [Fact]
    public void A_change_cannot_approve_itself()
    {
        _repository.Write(Approvals.FileName, "value sentinel\nvalue hunter2\n");
        _repository.Write("a.cs", Bad);
        Assert.Equal(2, Staged().Count);

        // Neither in one push, where the next commit can use it.
        var both = _repository.CommitAll();
        Assert.Equal(2, Pushed(New(both)).Count);
    }

    [Fact]
    public void An_approval_works_from_the_next_commit()
    {
        _repository.Write(Approvals.FileName, "value sentinel\nvalue hunter2\n");
        Assert.Empty(Staged());
        _repository.CommitAll();
        _repository.Write("a.cs", Bad);
        Assert.Empty(Staged());
        Assert.Empty(Pushed(New(_repository.CommitAll())));
    }

    [Fact]
    public void Private_words_cannot_be_approved()
    {
        _repository.Write(Approvals.FileName, "value Zorblax\n");
        Assert.Equal([Rules.PrivateWord], Staged().Select(f => f.Kind));
    }

    [Fact]
    public void The_message_is_checked_without_its_comments()
    {
        var checks = _repository.Checks();
        checks.Message($"Fix\n\n# {Bad}\n");
        Assert.Empty(checks.Findings);
        checks.Message($"Fix\n\nFor zorblax\n{Bad}\n");
        Assert.Equal([Rules.PrivateWord, Rules.Password], checks.Findings.Select(f => f.Kind));
    }

    [Fact]
    public void Identities_must_be_public()
    {
        _repository.Must("config", "user.email", RulesTests.Join("someone@some~company.com"));
        _repository.Write("a.cs", "fine\n");
        Assert.Equal(["the author of the commit", "the committer of the commit"], Staged().Select(f => f.Where));
        Assert.Equal(2, Pushed(New(_repository.CommitAll())).Count);

        _repository.Must("config", "user.email", "x@zorblax.example");
        Assert.Equal(2, Staged().Count(f => f.Kind == Rules.PrivateWord));
    }

    [Fact]
    public void Every_outgoing_commit_is_checked()
    {
        _repository.AddRemote();
        _repository.Must("push", "-q", "origin", "main");
        Assert.Empty(Pushed(New(_repository.Must("rev-parse", "HEAD"))));

        _repository.Must("switch", "-q", "-c", "work");
        _repository.Write("a.cs", Bad);
        _repository.CommitAll();
        File.Delete(Path.Combine(_repository.Folder, "a.cs"));
        var tip = _repository.CommitAll("Remove it");
        var clean = _repository.Must("rev-parse", "main");
        var finding = Assert.Single(Pushed(New(clean) + New(tip, "refs/heads/work")));
        Assert.Matches("^commit [0-9a-f]{7}, a.cs$", finding.Where);

        // Rewritten: other commits, same value.
        _repository.Must("commit", "-q", "--no-verify", "--amend", "-m", "Again");
        Assert.Single(Pushed(New(_repository.Must("rev-parse", "HEAD"), "refs/heads/work")));
    }

    [Fact]
    public void What_another_remote_has_is_not_published_here()
    {
        _repository.AddRemote("other");
        _repository.Write("a.cs", Bad);
        var tip = _repository.CommitAll();
        _repository.Must("push", "-q", "other", "main");
        Assert.Empty(Pushed(New(tip), "other"));
        Assert.Single(Pushed(New(tip), "origin"));
        Assert.Single(Pushed(New(tip), "https://example.com/x.git"));
    }

    [Fact]
    public void Names_and_tags_are_checked()
    {
        var tip = _repository.Must("rev-parse", "HEAD");
        Assert.Equal([Rules.PrivateWord], Pushed(New(tip, "refs/heads/fix-zorblax")).Select(f => f.Kind));

        _repository.Must("tag", "-a", "v1", "-m", Bad);
        var tag = _repository.Must("rev-parse", "refs/tags/v1");
        Assert.Equal("the message of a tag", Assert.Single(Pushed(New(tag, "refs/tags/v1"))).Where);
        Assert.Empty(Pushed($"(delete) {new string('0', 40)} refs/heads/zorblax {tip}\n"));
    }

    [Fact]
    public void A_merge_is_checked_only_for_what_it_adds()
    {
        _repository.Must("switch", "-q", "-c", "work");
        _repository.Write("a.cs", "one\n");
        _repository.CommitAll();
        _repository.Must("switch", "-q", "main");
        _repository.Write("b.cs", "two\n");
        _repository.CommitAll();
        _repository.Must("merge", "-q", "--no-commit", "--no-ff", "work");
        Assert.Empty(Staged());
        _repository.Write("a.cs", $"one\n{Bad}\n");
        Assert.Single(Staged());
        Assert.Single(Pushed(New(_repository.CommitAll("Merge"))));
    }

    [Fact]
    public void GitHub_uses_only_the_public_rules()
    {
        var before = _repository.Must("rev-parse", "HEAD");
        _repository.Write("a.cs", $"zorblax\n{Bad}\n");
        var head = _repository.CommitAll();
        foreach (var known in new[] { before, new string('0', 40), new string('a', 40) })
        {
            var checks = _repository.Checks(isPrivate: false);
            checks.Range(known, head, ["work"]);
            Assert.Equal([Rules.Password], checks.Findings.Select(f => f.Kind));
        }

        var (code, text) = _repository.Guard("ci", before, head);
        Assert.Equal(1, code);
        Assert.False(Leaks(text), text);
    }
}
