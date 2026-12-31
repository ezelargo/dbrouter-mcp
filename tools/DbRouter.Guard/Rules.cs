using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace DbRouter.Guard;

/// <summary>What can be recognized in one line of text. The kinds and their limits are in the contract of feature 005.</summary>
internal static partial class Rules
{
    public const string Password = "password";
    public const string ConnectionString = "connection string";
    public const string Network = "network address";
    public const string Token = "key or token";
    public const string PrivateKey = "private key";
    public const string Account = "cloud account";
    public const string Email = "email";
    public const string PrivateWord = "private word";

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // A line that takes longer stops the check, and with it the commit.
    private const int Timeout = 2_000;

    private const string SecretName =
        "(?:password|passwd|passphrase|pwd|secret|api[_-]?key|secret[_-]?access[_-]?key|(?:access|auth)[_-]?token)";

    private static readonly HashSet<string> ConfigurationFiles = new(
        [".yml", ".yaml", ".env", ".ini", ".toml", ".conf", ".cfg", ".config", ".properties"], StringComparer.OrdinalIgnoreCase);

    // Words that stand for a value in documents and code.
    private static readonly HashSet<string> Neutral = new(
        ["password", "passwd", "pwd", "secret", "null", "none", "true", "false", "string"], StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> OwnHosts = new(["localhost", "127.0.0.1", "."], StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> ExampleAccounts = ["123456789012", "111122223333", "000000000000"];

    /// <summary>The kinds of problem of a line, without what is approved.</summary>
    /// <param name="path">Only its extension counts; null if the text is not a file.</param>
    public static IEnumerable<string> Scan(string line, Approvals approvals, string? path = null)
    {
        var kinds = new List<string>();
        Add(Password, Passwords(line, path));
        Add(ConnectionString, Servers(line).Concat(Values(ConnectionUser(), line).Where(v => !IsPlaceholder(v) && v != "sa")));
        Add(Network, Addresses(line));
        Add(Token, Values(TokenShape(), line));
        Add(PrivateKey, Values(PrivateKeyHeader(), line));
        Add(Account, Values(AccountNumber(), line).Where(v => !ExampleAccounts.Contains(v)));
        Add(Email, Values(EmailAddress(), line).Where(v => !IsPublicAddress(v)));
        return kinds;

        void Add(string kind, IEnumerable<string> values)
        {
            if (values.Any(v => !approvals.IsValueApproved(v)))
            {
                kinds.Add(kind);
            }
        }
    }

    /// <summary>Addresses that belong to nobody, or to a service.</summary>
    public static bool IsPublicAddress(string address)
    {
        var at = address.LastIndexOf('@');
        var domain = address[(at + 1)..].ToLowerInvariant();
        return domain is "example.com" or "example.org" or "example.net" or "users.noreply.github.com"
            || domain.EndsWith(".example", StringComparison.Ordinal)
            || domain.EndsWith(".invalid", StringComparison.Ordinal)
            || domain.EndsWith(".test", StringComparison.Ordinal)
            || address.ToLowerInvariant() is "noreply@github.com" or "noreply@anthropic.com";
    }

    private static IEnumerable<string> Passwords(string line, string? path)
    {
        // An interpolated string has code between braces, not a value.
        var found = QuotedPassword().Matches(line)
            .Where(m => !(m.Groups["p"].Value.Contains('$') && m.Groups["v"].Value.Contains('{')))
            .Select(m => m.Groups["v"].Value)
            .Concat(Values(JoinedPassword(), line).Where(v => !v.Contains('(')))
            .Concat(Values(ElementPassword(), line))
            .Concat(Values(AddressPassword(), line));
        if (path is not null
            && (ConfigurationFiles.Contains(Path.GetExtension(path)) || Path.GetFileName(path).StartsWith(".env", StringComparison.OrdinalIgnoreCase)))
        {
            found = found.Concat(Values(PlainPassword(), line));
        }

        return found.Select(v => v.Trim()).Where(v => !IsPlaceholder(v) && !Neutral.Contains(v));
    }

    private static IEnumerable<string> Servers(string line) =>
        Values(ConnectionServer(), line)
            .Where(v => !IsPlaceholder(v) && !OwnHosts.Contains(v.Split(',', '\\', ':')[0]))
            .Concat(Values(DatabaseHost(), line));

    private static IEnumerable<string> Addresses(string line)
    {
        foreach (Match match in Version4().Matches(line))
        {
            if (match.Value.Split('.').All(p => int.Parse(p) <= 255)
                && IPAddress.TryParse(match.Value, out var address)
                && !IsReserved(address)
                && !BeforeVersion().IsMatch(line[..match.Index]))
            {
                yield return match.Value;
            }
        }

        foreach (Match match in Version6().Matches(line))
        {
            if (IPAddress.TryParse(match.Value, out var address)
                && address.AddressFamily == AddressFamily.InterNetworkV6
                && !IPAddress.IsLoopback(address)
                && !address.Equals(IPAddress.IPv6Any)
                && !match.Value.StartsWith("2001:db8:", StringComparison.OrdinalIgnoreCase))
            {
                yield return match.Value;
            }
        }
    }

    private static bool IsReserved(IPAddress address)
    {
        var b = address.GetAddressBytes();
        return b[0] == 127
            || (b[0], b[1], b[2]) is (192, 0, 2) or (198, 51, 100) or (203, 0, 113)
            || b.All(x => x == 0)
            || b.All(x => x == 255);
    }

    private static bool IsPlaceholder(string value) => Placeholder().IsMatch(value.Trim());

    private static IEnumerable<string> Values(Regex rule, string line) =>
        rule.Matches(line).Select(m => m.Groups["v"] is { Success: true } value ? value.Value : m.Value);

    [GeneratedRegex(@"^(?:\.{2,}|…|\*+|x{3,}|<.*>|\{.*\}|\[.*\]|%\w+%|\$\{.*\}|\$\(.*\)|\$(?:env:)?\w+|\\*)$", Options, Timeout)]
    private static partial Regex Placeholder();

    [GeneratedRegex(SecretName + """\\?["']?\s*(?::|=(?![=>]))\s*(?<p>[$@]*)\\?["'`](?<v>[^"'`]+?)\\?["'`]""", Options, Timeout)]
    private static partial Regex QuotedPassword();

    // Joined as in a connection string, a command line or an address; with spaces only between semicolons.
    [GeneratedRegex(SecretName + """(?:=|(?<=;\s*\w+)\s*=\s*)(?<v>[^\s;"'`,&<>=][^\s;"'`,&<>]*)""", Options, Timeout)]
    private static partial Regex JoinedPassword();

    [GeneratedRegex(@"<[\w:.-]*" + SecretName + @"[\w:.-]*>(?<v>[^<]+)</", Options, Timeout)]
    private static partial Regex ElementPassword();

    [GeneratedRegex(@"://[^/\s:@]+:(?<v>[^@\s/]+)@", Options, Timeout)]
    private static partial Regex AddressPassword();

    [GeneratedRegex(@"^\s*(?:export\s+)?[\w.-]*" + SecretName + """\s*[:=]\s*(?<v>[^\s#"'][^#]*)""", Options, Timeout)]
    private static partial Regex PlainPassword();

    [GeneratedRegex(
        """(?:(?<=;\s*)(?:server|data source|address|addr|network address|host)\s*=\s*(?:tcp:)?(?<v>[^;"'`\s(){}<>]+)|\b(?:server|data source|address|addr|network address|host)\s*=\s*(?:tcp:)?(?<v>[^;"'`\s(){}<>]+)(?=\s*;\s*[a-z][\w ]*=))""",
        Options, Timeout)]
    private static partial Regex ConnectionServer();

    [GeneratedRegex(
        """(?:(?<=;\s*)(?:user id|uid|username|user)\s*=\s*(?<v>[^;"'`\s]+)|\b(?:user id|uid|username|user)\s*=\s*(?<v>[^;"'`\s]+)(?=\s*;\s*[a-z][\w ]*=))""",
        Options, Timeout)]
    private static partial Regex ConnectionUser();

    [GeneratedRegex(@"[\w-]+(?:\.[\w-]+)*\.(?:rds\.amazonaws\.com|database\.windows\.net|database\.azure\.com)", Options, Timeout)]
    private static partial Regex DatabaseHost();

    [GeneratedRegex(@"(?<![\w.])(?:\d{1,3}\.){3}\d{1,3}(?!\.?\w)", Options, Timeout)]
    private static partial Regex Version4();

    [GeneratedRegex(@"version\W{0,4}$", Options, Timeout)]
    private static partial Regex BeforeVersion();

    [GeneratedRegex(@"(?<![\w:.])(?=[0-9a-f:]*[0-9a-f])(?:[0-9a-f]{0,4}:){2,7}[0-9a-f]{0,4}(?![\w:])", Options, Timeout)]
    private static partial Regex Version6();

    [GeneratedRegex(
        @"(?-i:\b(?:AKIA|ASIA)[A-Z0-9]{16}\b|\bgh[pousr]_[A-Za-z0-9]{20,}|\bgithub_pat_\w{20,}|\bxox[abeoprs]-[\w-]{10,}|\bAIza[\w-]{30,}|\bglpat-[\w-]{20,}|\bsk-[\w-]{20,}|\beyJ[\w-]{10,}\.eyJ[\w-]{10,})",
        Options, Timeout)]
    private static partial Regex TokenShape();

    [GeneratedRegex(@"-----BEGIN (?:[A-Z0-9]+ )*PRIVATE KEY", Options, Timeout)]
    private static partial Regex PrivateKeyHeader();

    [GeneratedRegex(@"\barn:aws[\w-]*:[\w-]*:[\w-]*:(?<v>\d{12})\b|\baccount\D{0,20}(?<v>\d{12})\b|\b(?<v>\d{12})\.(?:dkr|signin)\b|https://(?<v>[\w-]+)\.awsapps\.com", Options, Timeout)]
    private static partial Regex AccountNumber();

    [GeneratedRegex(@"[\w.+%-]+@[\w-]+(?:\.[\w-]+)*\.[a-z]{2,}\b", Options, Timeout)]
    private static partial Regex EmailAddress();
}
