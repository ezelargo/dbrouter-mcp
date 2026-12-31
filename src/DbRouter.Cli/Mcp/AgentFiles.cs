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

    public IReadOnlyList<string> CodexArguments(string server, string? folder = null)
    {
        var user = CodexServers(Read(CodexFile) ?? "", server);
        if (user is null || SelectServer(user.Keys, server) is not { } name)
        {
            return [];
        }

        var notice = CallNotice.FromArguments(user[name]);
        foreach (var parent in Parents(folder))
        {
            var path = Path.Combine(parent, ".codex", "config.toml");
            if (!File.Exists(path))
            {
                continue;
            }

            if (Read(path) is not { } text || CodexServers(text, server) is not { } project)
            {
                return [];
            }

            if (project.Count == 0)
            {
                continue;
            }

            var selected = SelectServer(project.Keys.Append(name).Distinct(StringComparer.Ordinal), server);
            if (selected != name || (project.TryGetValue(name, out var args) && CallNotice.FromArguments(args) != notice))
            {
                return [];
            }
        }

        return user[name];
    }

    // Parse complete assignments so a quoted delimiter or a comment cannot start a new setting.
    // Unsupported syntax (including triple-quoted strings) disables SQL for this file.
    private static Dictionary<string, List<string>>? CodexServers(string text, string server)
    {
        var servers = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        List<string>? current = null;
        var hasArgs = false;
        var statement = new System.Text.StringBuilder();
        var depth = 0;
        foreach (Match token in TomlToken().Matches(text + "\n"))
        {
            var value = token.Value;
            switch (value[0])
            {
                case '#':
                    continue;
                case '"':
                case '\'':
                    if (value.Length == 1 || value.StartsWith(new string(value[0], 3), StringComparison.Ordinal))
                    {
                        return null;
                    }
                    break;
                case '[':
                case '{':
                    depth++;
                    break;
                case ']':
                case '}':
                    if (--depth < 0)
                    {
                        return null;
                    }
                    break;
                case '\n' when depth == 0:
                    var line = statement.ToString().Trim();
                    statement.Clear();
                    if (line.StartsWith('['))
                    {
                        current = null;
                        hasArgs = false;
                        var section = CodexSection().Match(line);
                        if (section.Success && IsSameServer(section.Groups["name"].Value, server))
                        {
                            current = [];
                            if (!servers.TryAdd(section.Groups["name"].Value, current))
                            {
                                return null;
                            }
                        }
                    }
                    else if (current is not null && ArgsKey().Match(line) is { Success: true } key)
                    {
                        if (hasArgs || !ReadArray(line[key.Length..].Trim(), current))
                        {
                            return null;
                        }
                        hasArgs = true;
                    }
                    continue;
            }

            statement.Append(value);
        }

        return depth == 0 ? servers : null;
    }

    private static bool ReadArray(string array, List<string> arguments)
    {
        if (!array.StartsWith('[') || !array.EndsWith(']'))
        {
            return false;
        }

        var expectString = true;
        foreach (Match token in TomlToken().Matches(array[1..^1]))
        {
            var value = token.Value;
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            if (expectString && value.Length >= 2 && value[0] is '"' or '\'')
            {
                try
                {
                    arguments.Add(value[0] == '\'' ? value[1..^1] : JsonSerializer.Deserialize<string>(value)!);
                }
                catch (JsonException)
                {
                    return false;
                }
            }
            else if (expectString || value != ",")
            {
                return false;
            }

            expectString = !expectString;
        }

        return true;
    }

    [GeneratedRegex("""^\[\s*mcp_servers\s*\.\s*(?:"(?<name>[^"]+)"|'(?<name>[^']+)'|(?<name>[\w-]+))\s*\]$""")]
    private static partial Regex CodexSection();

    [GeneratedRegex("""^(?:args|"args"|'args')\s*=\s*""")]
    private static partial Regex ArgsKey();

    [GeneratedRegex("""["]{3}|'{3}|"(?:[^"\\\r\n]|\\[^\r\n])*"|'[^'\r\n]*'|#[^\n]*|[^"'#\[\]{}\n,]+|[\s\S]""")]
    private static partial Regex TomlToken();

    private static string? SelectServer(IEnumerable<string> names, string server)
    {
        string? candidate = null;
        var count = 0;
        foreach (var name in names)
        {
            if (name == server)
            {
                return name;
            }

            if (IsSameServer(name, server))
            {
                candidate = name;
                count++;
            }
        }

        return count == 1 ? candidate : null;
    }

    private static List<string>? ArgumentsOf(JsonElement? parent, string server)
    {
        if (Property(parent, Servers) is not { ValueKind: JsonValueKind.Object } servers)
        {
            return null;
        }

        var names = servers.EnumerateObject().Select(s => s.Name).Where(n => IsSameServer(n, server)).ToList();
        if (names.Count == 0)
        {
            return null;
        }

        return SelectServer(names, server) is { } name
            && Property(servers.GetProperty(name), "args") is { ValueKind: JsonValueKind.Array } arguments
                ? [.. arguments.EnumerateArray().Where(a => a.ValueKind == JsonValueKind.String).Select(a => a.GetString()!)]
                : [];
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
