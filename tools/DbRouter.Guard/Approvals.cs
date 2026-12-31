namespace DbRouter.Guard;

/// <summary>The exact examples, files and identities that are public on purpose.</summary>
internal sealed class Approvals
{
    public const string FileName = "tools/DbRouter.Guard/approved.txt";

    public static readonly Approvals Empty = new();

    private readonly HashSet<string> _values = new(StringComparer.Ordinal);
    private readonly HashSet<string> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _identities = new(StringComparer.OrdinalIgnoreCase);

    public static Approvals Parse(string text)
    {
        var approvals = new Approvals();
        foreach (var line in text.Split('\n').Select(l => l.Trim()))
        {
            if (Split(line) is var (kind, value))
            {
                (kind switch { "value" => approvals._values, "file" => approvals._files, _ => approvals._identities }).Add(value);
            }
        }

        return approvals;
    }

    /// <summary>Whether a line of the file is an approval, whose value the public rules do not check.</summary>
    public static bool IsApproval(string line) => Split(line.Trim()) is not null;

    public bool IsValueApproved(string value) => _values.Contains(value);

    public bool IsFileApproved(string id) => _files.Contains(id);

    public bool IsIdentityApproved(string address) => _identities.Contains(address);

    private static (string Kind, string Value)? Split(string line)
    {
        var parts = line.Split(' ', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return parts is ["value" or "file" or "identity", _] ? (parts[0], parts[1]) : null;
    }
}
