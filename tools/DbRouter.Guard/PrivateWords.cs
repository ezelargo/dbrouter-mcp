using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DbRouter.Guard;

/// <summary>The words that only this developer knows. The file is never in a repository, and its words are never shown.</summary>
internal sealed class PrivateWords
{
    private const string SourcesKey = "sources=";
    private const string Manual = "[manual]";
    private const string Ignored = "[ignored]";
    private const string Generated = "[generated]";

    // Names of environments and other words that say nothing about anybody.
    private static readonly HashSet<string> Common = new(
        [
            "dev", "development", "test", "testing", "uat", "qa", "staging", "prod", "production", "localhost", "local", "master",
            "none", "default", "sqlserver", "server", "database", "host",
        ],
        StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, List<string>> _sections;
    private readonly string _sources;
    private readonly Regex? _rule;

    private PrivateWords(string sources, Dictionary<string, List<string>> sections)
    {
        _sources = sources;
        _sections = sections;
        var words = Words.ToList();
        _rule = words.Count == 0 ? null : RuleFor(words);
    }

    public IEnumerable<string> Words => _sections[Manual].Concat(_sections[Generated])
        .Except(_sections[Ignored], StringComparer.OrdinalIgnoreCase)
        .Distinct(StringComparer.OrdinalIgnoreCase);

    public static string DefaultPath() =>
        Environment.GetEnvironmentVariable("DBROUTER_PRIVATE_WORDS") is { Length: > 0 } path
            ? path
            : Path.Combine(
                ListSource.FolderOf("LOCALAPPDATA", Environment.SpecialFolder.LocalApplicationData),
                "dbrouter", "private-words.txt");

    public bool IsMatch(string text) => _rule?.IsMatch(text) ?? false;

    /// <summary>The list, ready to be used by a check.</summary>
    public static PrivateWords Load(string path, IReadOnlyList<ListSource> sources)
    {
        var words = Read(path)
            ?? throw new GuardException("There is no private list. Create it with: words refresh (or words init for an empty one).");
        return words._sources == ListSource.Fingerprint(sources)
            ? words
            : throw new GuardException("The private list is out of date: the dbrouter servers changed. Run: words refresh");
    }

    public static bool Create(string path, IReadOnlyList<ListSource> sources)
    {
        if (File.Exists(path))
        {
            return false;
        }

        // Only right when there is nothing to build it from.
        new PrivateWords(ListSource.Fingerprint(sources), EmptySections()).Save(path);
        return true;
    }

    /// <summary>Replaces the generated words; any source that fails leaves the list as it was.</summary>
    public static PrivateWords Refresh(string path, IReadOnlyList<ListSource> sources)
    {
        var sections = Read(path)?._sections ?? EmptySections();
        sections[Generated] =
        [
            .. sources.SelectMany(s => s.Names())
                .Select(w => w.Trim())
                .Where(w => w.Length >= 3 && !Common.Contains(w))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase),
        ];
        var words = new PrivateWords(ListSource.Fingerprint(sources), sections);
        words.Save(path);
        return words;
    }

    private static Dictionary<string, List<string>> EmptySections() =>
        new() { [Manual] = [], [Ignored] = [], [Generated] = [] };

    private static Regex RuleFor(IEnumerable<string> words) => new(
        $@"(?<![\p{{L}}\p{{N}}])(?:{string.Join('|', words.OrderByDescending(w => w.Length).Select(Regex.Escape))})(?![\p{{L}}\p{{N}}])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(2));

    private static PrivateWords? Read(string path)
    {
        string[] lines;
        try
        {
            lines = File.ReadAllLines(path);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new GuardException("The private list exists but cannot be read from here. Run git outside the sandbox.");
        }

        var sections = EmptySections();
        var seen = new HashSet<string>();
        string? sources = null;
        List<string>? section = null;
        foreach (var line in lines.Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')))
        {
            if (sections.TryGetValue(line, out var next))
            {
                section = next;
                seen.Add(line);
            }
            else if (section is not null)
            {
                section.Add(line);
            }
            else if (sources is null && line.StartsWith(SourcesKey, StringComparison.Ordinal))
            {
                sources = line[SourcesKey.Length..];
            }
            else
            {
                throw Invalid();
            }
        }

        return sources is not null && seen.Count == sections.Count ? new PrivateWords(sources, sections) : throw Invalid();

        static GuardException Invalid() => new("The private list is not valid. Repair it, or delete it and run: words refresh");
    }

    private void Save(string path)
    {
        var text = new StringBuilder("# Private words of the dbrouter guard. Never put this file in a repository.\n")
            .Append(SourcesKey).Append(_sources).Append('\n');
        foreach (var (name, note) in new[]
        {
            (Manual, "Add here other names that must not be published, one per line."),
            (Ignored, "Words of the generated section that are also normal words, and can be published."),
            (Generated, "Written by: words refresh"),
        })
        {
            text.Append('\n').Append(name).Append("\n# ").Append(note).Append('\n');
            _sections[name].ForEach(w => text.Append(w).Append('\n'));
        }

        // Whole or nothing: a check can be reading it.
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + ".new";
        File.WriteAllText(temporary, text.ToString());
        File.Move(temporary, path, overwrite: true);
    }
}

/// <summary>A dbrouter server configured in Claude Code, whose program can list its connections.</summary>
internal sealed record ListSource(string Program, IReadOnlyList<string> Options)
{
    private static readonly HashSet<string> Relevant =
        ["--store", "--profile", "--env", "--aws-profile", "--aws-region", "--secret-prefix"];

    public static IReadOnlyList<ListSource> FromClaude()
    {
        var folder = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } configured
            ? configured
            : FolderOf("USERPROFILE", Environment.SpecialFolder.UserProfile);
        return FromClaude(Path.Combine(folder, ".claude.json"));
    }

    /// <summary>
    /// The variable goes first: the sandbox of Codex runs as another Windows user, whose own folders have
    /// nothing, and keeps the variables of the real one.
    /// </summary>
    internal static string FolderOf(string variable, Environment.SpecialFolder folder) =>
        Environment.GetEnvironmentVariable(variable) is { Length: > 0 } path
            ? path
            : Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);

    public static IReadOnlyList<ListSource> FromClaude(string file)
    {
        if (!File.Exists(file))
        {
            return [];
        }

        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var json = JsonDocument.Parse(stream);
            var owners = new List<JsonElement> { json.RootElement };
            if (Property(json.RootElement, "projects") is { } projects)
            {
                owners.AddRange(projects.EnumerateObject().Select(p => p.Value));
            }

            return
            [
                .. owners.Select(o => Property(o, "mcpServers")).OfType<JsonElement>()
                    .SelectMany(s => s.EnumerateObject())
                    .Select(s => From(s.Value)).OfType<ListSource>()
                    .DistinctBy(s => s.Key)
                    .OrderBy(s => s.Key, StringComparer.Ordinal),
            ];
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            throw new GuardException("The configuration of Claude Code could not be read, to know if the private list is up to date. Try again.");
        }
    }

    public static string Fingerprint(IReadOnlyList<ListSource> sources) => sources.Count == 0
        ? "none"
        : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', sources.Select(s => s.Key)))));

    /// <summary>The names of the profile, clients, connections, servers and databases. The command never prints a password.</summary>
    public IEnumerable<string> Names()
    {
        var start = new ProcessStartInfo(Program)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var argument in new[] { "connections", "list", "--details" }.Concat(Options))
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(start)!;
            process.StandardInput.Close();
            var error = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode == 0)
            {
                return [.. Options.SkipWhile(o => o != "--profile").Skip(1).Take(1), .. Parse(output)];
            }
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Told below, without the path.
        }

        throw new GuardException(
            "The connections of a configured dbrouter server could not be listed, so the private list was not changed. "
            + "If they are in AWS, sign in again (aws sso login) and connect the VPN.");
    }

    /// <summary>Reads the columns with names from the table that <c>connections list --details</c> prints.</summary>
    internal static IEnumerable<string> Parse(string table)
    {
        var lines = table.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0 || !lines[0].StartsWith("NAME", StringComparison.Ordinal))
        {
            return [];
        }

        var columns = Regex.Matches(lines[0], @"\S+(?: \S+)*").ToList();
        var names = new List<string>();
        for (var i = 0; i < columns.Count; i++)
        {
            var start = columns[i].Index;
            var end = i + 1 < columns.Count ? columns[i + 1].Index : int.MaxValue;
            foreach (var cell in lines.Skip(1).Where(l => l.Length > start).Select(l => l[start..Math.Min(end, l.Length)].Trim()))
            {
                switch (columns[i].Value)
                {
                    case "NAME" or "TENANT" or "DATABASE":
                        names.Add(cell);
                        break;
                    case "SERVER":
                        names.Add(Regex.Replace(cell, @"^tcp:|[\\,].*$", "", RegexOptions.IgnoreCase));
                        break;
                }
            }
        }

        return names.Where(n => n is not ("-" or "." or "127.0.0.1"));
    }

    private string Key => string.Join(' ', Options.Prepend(Path.GetFileNameWithoutExtension(Program)));

    private static ListSource? From(JsonElement server)
    {
        if (Property(server, "command", JsonValueKind.String)?.GetString() is not { } program
            || !Path.GetFileNameWithoutExtension(program).Equals("dbrouter", StringComparison.OrdinalIgnoreCase)
            || Property(server, "args", JsonValueKind.Array) is not { } array)
        {
            return null;
        }

        var arguments = array.EnumerateArray().Select(a => a.ToString()).SelectMany(a => a.StartsWith("--", StringComparison.Ordinal) ? a.Split('=', 2) : [a]).ToList();
        var options = new List<string>();
        for (var i = 0; i + 1 < arguments.Count; i++)
        {
            if (Relevant.Contains(arguments[i]))
            {
                options.AddRange([arguments[i], arguments[++i]]);
            }
        }

        return arguments.Contains("serve") ? new ListSource(program, options) : null;
    }

    private static JsonElement? Property(JsonElement parent, string name, JsonValueKind kind = JsonValueKind.Object) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value) && value.ValueKind == kind ? value : null;
}
