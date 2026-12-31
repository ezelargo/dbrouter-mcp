using System.Text;

namespace DbRouter.Guard;

/// <summary>The checks of a commit, a message and a push.</summary>
/// <param name="words">Null on GitHub, which has no private list.</param>
internal sealed class Checks(Git git, PrivateWords? words)
{
    // The commit that brought the approvals. Everything up to here was reviewed by hand.
    private const string Baseline = "60454e0eaa27ef8decd23e6ff429b5b16356ecda";

    private const string UseExample = "Use an invented example such as example-host or clientA_dev, or have the exact value approved first.";
    private const string RemoveWord = "Replace it with a generic name such as clientA.";
    private const string UseIdentity = "Set a public address with git config user.email.";

    private readonly Dictionary<string, Approvals> _approvals = [];
    private readonly List<Finding> _findings = [];

    public IReadOnlyList<Finding> Findings => _findings;

    public void Commit()
    {
        var approvals = ApprovalsAt("HEAD");
        Files(git.Staged(), approvals, "");
        foreach (var role in new[] { "author", "committer" })
        {
            Identity(git.Read("var", $"GIT_{role.ToUpperInvariant()}_IDENT"), approvals, $"the {role} of the commit");
        }
    }

    public void Message(string text)
    {
        var (code, output, _) = git.Run(Encoding.UTF8.GetBytes(text), "stripspace", "--strip-comments");
        if (code != 0)
        {
            throw new GuardException("The message could not be read.");
        }

        Lines(Encoding.UTF8.GetString(output), ApprovalsAt("HEAD"), "the commit message");
    }

    /// <param name="updates">As git gives them: local name, local id, remote name and remote id in each line.</param>
    public void Push(string remote, string updates)
    {
        var tips = new List<string>();
        foreach (var update in updates.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(u => u.Trim().Split(' ')))
        {
            if (update.Length != 4)
            {
                throw new GuardException("What is being pushed could not be read.");
            }

            if (update[1].Any(c => c != '0'))
            {
                Reference(update[2], ApprovalsAt(update[1]));
                tips.Add(Peel(update[1]));
            }
        }

        // What another remote has is not published in this one.
        var known = remote.Any(c => !char.IsLetterOrDigit(c) && c is not ('-' or '_' or '.' or '/')) || remote.Length == 0
            ? []
            : new[] { $"--remotes={remote}" };
        Commits(tips, known);
    }

    /// <summary>The commits of <paramref name="head"/> that <paramref name="before"/> does not have, if it is known.</summary>
    public void Range(string before, string head, IEnumerable<string> references)
    {
        var tip = Peel(head);
        foreach (var reference in references)
        {
            Reference(reference, ApprovalsAt(tip));
        }

        Commits([tip], before.Any(c => c != '0') && Exists(before) ? [before] : []);
    }

    private void Commits(List<string> tips, string[] known)
    {
        if (tips.Count == 0)
        {
            return;
        }

        if (Exists(Baseline))
        {
            known = [.. known, Baseline];
        }

        var commits = git.Read(["rev-list", "--reverse", .. tips.Distinct(), "--not", .. known])
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);
        foreach (var commit in commits)
        {
            var (headers, message) = Parse(git.Read("cat-file", "commit", commit));
            var parents = headers.Where(h => h.Name == "parent").Select(h => h.Value).ToList();
            var approvals = parents.Count == 0 ? Approvals.Empty : ApprovalsAt(parents[0]);
            var name = $"commit {commit[..7]}";
            Files(git.ChangesOf(commit, parents), approvals, name + ", ");
            Lines(message, approvals, "the message of " + name);
            foreach (var (role, value) in headers.Where(h => h.Name is "author" or "committer"))
            {
                Identity(value, approvals, $"the {role} of {name}");
            }
        }
    }

    private void Reference(string name, Approvals approvals) =>
        Lines(name.Replace("refs/heads/", "").Replace("refs/tags/", ""), approvals, "the name of a branch or tag", numbered: false);

    /// <summary>The commit under a tag, whose message and author are checked on the way.</summary>
    private string Peel(string id)
    {
        while (git.TryRead("cat-file", "-t", id)?.Trim() is var type && type != "commit")
        {
            if (type != "tag")
            {
                throw new GuardException("Only commits and tags can be checked.");
            }

            var (headers, message) = Parse(git.Read("cat-file", "tag", id));
            var approvals = ApprovalsAt(id);
            Lines(message, approvals, "the message of a tag");
            foreach (var tagger in headers.Where(h => h.Name == "tagger"))
            {
                Identity(tagger.Value, approvals, "the author of a tag");
            }

            id = headers.First(h => h.Name == "object").Value;
        }

        return id;
    }

    private void Files(IReadOnlyList<Change> changes, Approvals approvals, string prefix)
    {
        var files = changes.Where(c => c.Mode != "160000").ToList();
        var contents = git.Objects(files.SelectMany(c => c.OldIds.Append(c.NewId)));
        if (changes.Count > 1 && changes.Any(c => c.Path == Approvals.FileName))
        {
            Add(prefix + Approvals.FileName, null, "approvals changed together with other files",
                "Commit them alone, with the approval of the maintainer: a change cannot approve itself.");
        }

        foreach (var change in changes)
        {
            var isHidden = Scan(change.Path, approvals, null).Any();
            var where = prefix + (isHidden ? "a file whose name is not shown" : change.Path);
            if (isHidden)
            {
                Kinds(change.Path, approvals, null, prefix + "the name of a file", null);
            }

            if (change.Mode == "160000" || approvals.IsFileApproved(change.NewId))
            {
                continue;
            }

            if (TextDecoder.Decode(contents[change.NewId]) is not { } text)
            {
                Add(where, null, "it is not text, or is too big, so it cannot be checked", $"Remove it, or have this version approved first: file {change.NewId}");
                continue;
            }

            var old = change.OldIds
                .SelectMany(o => (TextDecoder.Decode(contents[o]) ?? "").Split('\n'))
                .Select(l => l.TrimEnd('\r'))
                .ToHashSet(StringComparer.Ordinal);
            Lines(text, approvals, where, change.Path, old);
        }
    }

    private void Lines(
        string text, Approvals approvals, string where, string? path = null, HashSet<string>? old = null, bool numbered = true)
    {
        var number = 0;
        foreach (var line in text.Split('\n').Select(l => l.TrimEnd('\r')))
        {
            number++;
            if (old?.Contains(line) != true)
            {
                Kinds(line, approvals, path, where, numbered ? number : null);
            }
        }
    }

    private void Kinds(string line, Approvals approvals, string? path, string where, int? number)
    {
        foreach (var kind in Scan(line, approvals, path))
        {
            Add(where, number, kind, kind == Rules.PrivateWord ? RemoveWord : UseExample);
        }
    }

    private IEnumerable<string> Scan(string line, Approvals approvals, string? path)
    {
        var kinds = path == Approvals.FileName && Approvals.IsApproval(line) ? [] : Rules.Scan(line, approvals, path);
        return words?.IsMatch(line) == true ? kinds.Append(Rules.PrivateWord) : kinds;
    }

    /// <param name="value">Name, address between angles, and date.</param>
    private void Identity(string value, Approvals approvals, string where)
    {
        var start = value.LastIndexOf('<');
        var end = value.LastIndexOf('>');
        var address = start >= 0 && end > start ? value[(start + 1)..end] : "";
        if (words?.IsMatch(value) == true)
        {
            Add(where, null, Rules.PrivateWord, UseIdentity);
        }
        else if (!approvals.IsIdentityApproved(address) && (!address.Contains('@') || !Rules.IsPublicAddress(address)))
        {
            Add(where, null, "an address that is not approved", UseIdentity);
        }
    }

    private void Add(string where, int? line, string kind, string fix) => _findings.Add(new Finding(where, line, kind, fix));

    private bool Exists(string commit) => git.TryRead("cat-file", "-e", commit + "^{commit}") is not null;

    // The file as it was before the change.
    private Approvals ApprovalsAt(string commit)
    {
        if (!_approvals.TryGetValue(commit, out var approvals))
        {
            approvals = git.TryRead("show", $"{commit}:{Approvals.FileName}") is { } text ? Approvals.Parse(text) : Approvals.Empty;
            _approvals[commit] = approvals;
        }

        return approvals;
    }

    private static (List<(string Name, string Value)> Headers, string Message) Parse(string raw)
    {
        var end = raw.IndexOf("\n\n", StringComparison.Ordinal);
        var headers = (end < 0 ? raw : raw[..end]).Split('\n')
            .Where(l => l.Length > 0 && l[0] != ' ')
            .Select(l => l.Split(' ', 2))
            .Select(p => (p[0], p.Length > 1 ? p[1] : ""))
            .ToList();
        return (headers, end < 0 ? "" : raw[(end + 2)..]);
    }
}
