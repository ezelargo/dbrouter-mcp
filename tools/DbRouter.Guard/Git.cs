using System.Diagnostics;
using System.Text;

namespace DbRouter.Guard;

/// <summary>A path that a commit adds or changes, with its content and the contents it replaces.</summary>
internal sealed record Change(string Path, string Mode, string NewId, IReadOnlyList<string> OldIds);

/// <summary>Runs git in one repository. Reads objects, so that no setting can hide their content.</summary>
internal sealed class Git(string folder, IReadOnlyDictionary<string, string>? environment = null)
{
    private const string EmptyTree = "4b825dc642cb6eb9a060e54bf8d69288fbee4904";

    public string Folder => folder;

    public Git With(IReadOnlyDictionary<string, string> variables) => new(folder, variables);

    /// <summary>The output of a command that must work.</summary>
    public string Read(params string[] arguments) => Encoding.UTF8.GetString(ReadBytes(null, arguments));

    public string? TryRead(params string[] arguments)
    {
        var (code, output, _) = Run(null, arguments);
        return code == 0 ? Encoding.UTF8.GetString(output) : null;
    }

    public (int Code, byte[] Output, string Error) Run(byte[]? input, params string[] arguments)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = folder,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        foreach (var (name, value) in environment ?? new Dictionary<string, string>())
        {
            start.Environment[name] = value;
        }

        using var process = Process.Start(start) ?? throw new GuardException("git could not be started.");
        var error = process.StandardError.ReadToEndAsync();
        var writing = Task.Run(() =>
        {
            try
            {
                process.StandardInput.BaseStream.Write(input ?? []);
                process.StandardInput.Close();
            }
            catch (IOException)
            {
                // git ended without reading it all; its exit code tells.
            }
        });
        using var output = new MemoryStream();
        process.StandardOutput.BaseStream.CopyTo(output);
        process.WaitForExit();
        writing.Wait();
        return (process.ExitCode, output.ToArray(), error.Result);
    }

    /// <summary>What is staged, compared with the commit, or both sides of a merge, it goes on.</summary>
    public IReadOnlyList<Change> Staged()
    {
        var parents = new[] { "HEAD", "MERGE_HEAD" }.Where(p => TryRead("rev-parse", "-q", "--verify", p) is not null).ToList();
        return Group(
            parents.DefaultIfEmpty(EmptyTree)
                .Select(p => Read("diff-index", "--cached", "-r", "-z", "--no-renames", "--no-abbrev", p)).ToList());
    }

    public IReadOnlyList<Change> ChangesOf(string commit, IReadOnlyList<string> parents) => Group(
        parents.DefaultIfEmpty(EmptyTree)
            .Select(p => Read("diff-tree", "-r", "-z", "--no-renames", "--no-abbrev", p, commit)).ToList());

    /// <summary>The contents of objects, by id.</summary>
    public Dictionary<string, byte[]> Objects(IEnumerable<string> ids)
    {
        var wanted = ids.Distinct().ToList();
        var contents = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (wanted.Count == 0)
        {
            return contents;
        }

        var output = ReadBytes(Encoding.ASCII.GetBytes(string.Join('\n', wanted) + "\n"), "cat-file", "--batch");
        var position = 0;
        foreach (var id in wanted)
        {
            var end = Array.IndexOf(output, (byte)'\n', position);
            var header = Encoding.ASCII.GetString(output, position, end - position).Split(' ');
            if (header.Length != 3 || !int.TryParse(header[2], out var size))
            {
                throw new GuardException("An object of the repository could not be read.");
            }

            contents[id] = output[(end + 1)..(end + 1 + size)];
            position = end + size + 2;
        }

        return contents;
    }

    private byte[] ReadBytes(byte[]? input, params string[] arguments)
    {
        var (code, output, _) = Run(input, arguments);

        // The error of git is not shown: it can have a name.
        return code == 0 ? output : throw new GuardException($"git {arguments[0]} failed.");
    }

    // With several parents, only what is different from all of them is new.
    private static List<Change> Group(List<string> comparisons)
    {
        var changes = new Dictionary<string, List<(string Mode, string New, string Old)>>(StringComparer.Ordinal);
        foreach (var parts in comparisons.Select(c => c.Split('\0', StringSplitOptions.RemoveEmptyEntries)))
        {
            for (var i = 0; i + 1 < parts.Length; i += 2)
            {
                var fields = parts[i].TrimStart(':').Split(' ');
                if (!changes.TryGetValue(parts[i + 1], out var versions))
                {
                    changes[parts[i + 1]] = versions = [];
                }

                versions.Add((fields[1], fields[3], fields[2]));
            }
        }

        return
        [
            .. changes
                .Where(c => c.Value.Count == comparisons.Count && c.Value[0].Mode != "000000")
                .Select(c => new Change(
                    c.Key, c.Value[0].Mode, c.Value[0].New, [.. c.Value.Select(v => v.Old).Where(o => o.Any(x => x != '0'))])),
        ];
    }
}
