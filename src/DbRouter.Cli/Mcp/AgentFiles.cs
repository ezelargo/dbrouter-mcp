using System.Text.Json;
using System.Text.RegularExpressions;

namespace DbRouter.Cli.Mcp;

/// <summary>
/// Where the agents keep their MCP servers. Only the arguments of one server are read from them, and
/// nothing is ever written. Whatever cannot be read counts as not configured.
/// </summary>
public sealed partial record AgentFiles(string ClaudeFile, string CodexFile)
{
    private const string Servers = "mcpServers";

    public static AgentFiles Default()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return new AgentFiles(
            Path.Combine(Folder("CLAUDE_CONFIG_DIR") ?? home, ".claude.json"),
            Path.Combine(Folder("CODEX_HOME") ?? Path.Combine(home, ".codex"), "config.toml"));

        static string? Folder(string variable) =>
            Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value ? value : null;
    }

    /// <summary>As Claude Code does, the server of the folder wins over the one of the project, and that over the one of the user.</summary>
    /// <param name="folder">Where the agent works; the project can be one of its parents.</param>
    public IReadOnlyList<string> ClaudeArguments(string server, string? folder)
    {
        var folders = Parents(folder);
        using var user = ReadJson(ClaudeFile);
        if (Property(user?.RootElement, "projects") is { ValueKind: JsonValueKind.Object } projects)
        {
            foreach (var parent in folders)
            {
                foreach (var project in projects.EnumerateObject().Where(p => IsSame(p.Name, parent)))
                {
                    if (ArgumentsOf(project.Value, server) is { } local)
                    {
                        return local;
                    }
                }
            }
        }

        foreach (var parent in folders)
        {
            using var shared = ReadJson(Path.Combine(parent, ".mcp.json"));
            if (ArgumentsOf(shared?.RootElement, server) is { } project)
            {
                return project;
            }
        }

        return ArgumentsOf(user?.RootElement, server) ?? [];
    }

    /// <summary>Reads only the strings of the server's section, which is all that is needed of the TOML format.</summary>
    public IReadOnlyList<string> CodexArguments(string server)
    {
        var strings = new List<string>();
        var inside = false;
        foreach (var line in (Read(CodexFile) ?? "").Split('\n'))
        {
            if (CodexSection().Match(line) is { Success: true } section)
            {
                inside = section.Groups["name"] is { Success: true } name && IsSameServer(name.Value.Trim('"', '\''), server);
            }
            else if (inside)
            {
                strings.AddRange(TomlString().Matches(line).Select(m => m.Value[1..^1]));
            }
        }

        return strings;
    }

    // Any section ends the one before; only those of a server have a name.
    [GeneratedRegex("""^\[(mcp_servers\.(?<name>"[^"]+"|'[^']+'|[\w-]+)\]|[^"',]*)""")]
    private static partial Regex CodexSection();

    [GeneratedRegex("""
        "(?:[^"\\]|\\.)*"|'[^']*'
        """, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex TomlString();

    private static List<string>? ArgumentsOf(JsonElement? parent, string server)
    {
        if (Property(parent, Servers) is not { ValueKind: JsonValueKind.Object } servers)
        {
            return null;
        }

        foreach (var entry in servers.EnumerateObject().Where(s => IsSameServer(s.Name, server)))
        {
            return Property(entry.Value, "args") is { ValueKind: JsonValueKind.Array } arguments
                ? [.. arguments.EnumerateArray().Where(a => a.ValueKind == JsonValueKind.String).Select(a => a.GetString()!)]
                : [];
        }

        return null;
    }

    private static JsonElement? Property(JsonElement? parent, string name) =>
        parent is { ValueKind: JsonValueKind.Object } value && value.TryGetProperty(name, out var found) ? found : null;

    // An agent can change the characters of the name that do not fit in the name of a tool.
    private static bool IsSameServer(string configured, string called) =>
        string.Equals(configured.Replace('-', '_'), called.Replace('-', '_'), StringComparison.Ordinal);

    private static bool IsSame(string folder, string other) =>
        string.Equals(
            folder.Replace('\\', '/').TrimEnd('/'), other.Replace('\\', '/').TrimEnd('/'), StringComparison.OrdinalIgnoreCase);

    private static List<string> Parents(string? folder)
    {
        var parents = new List<string>();
        for (var parent = Path.IsPathFullyQualified(folder ?? "") ? folder : null; parent is not null; parent = Path.GetDirectoryName(parent))
        {
            parents.Add(parent);
        }

        return parents;
    }

    private static JsonDocument? ReadJson(string file)
    {
        try
        {
            return Read(file) is { } text ? JsonDocument.Parse(text) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The agent can be writing the file at the same time.</summary>
    private static string? Read(string file)
    {
        try
        {
            if (!File.Exists(file))
            {
                return null;
            }

            using var reader = new StreamReader(
                new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            return reader.ReadToEnd();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
