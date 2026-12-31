using DbRouter.Core.Names;
using DbRouter.Core.Queries;
using ModelContextProtocol;

namespace DbRouter.Cli.Mcp;

/// <summary>How much of the query the notice shows.</summary>
public enum ShowSql
{
    None,
    Short,
    Full,
}

/// <summary>
/// Tells the developer which connection a call uses while it runs, as its progress message. Without
/// it the terminal shows only the name of the MCP server, which is the same for every client.
/// </summary>
public sealed record CallNotice
{
    public static readonly Limit CharsLimit = new(80, 10, 5_000);

    /// <summary>The most that is shown of a full query.</summary>
    private const int FullChars = 5_000;

    public ShowSql Sql { get; init; }

    /// <summary>Characters of the query shown with <see cref="ShowSql.Short"/>.</summary>
    public int Chars { get; init; } = CharsLimit.Default;

    /// <param name="progress">Does nothing if the agent did not ask for progress.</param>
    public void Announce(IProgress<ProgressNotificationValue>? progress, string connection, string? sql = null)
    {
        if (progress is not null && Text(connection, sql) is { } text)
        {
            // No total: how long a query takes is not known, and agents would show a percentage.
            progress.Report(new ProgressNotificationValue { Progress = 1, Message = text });
        }
    }

    /// <summary>Null if the connection is not a name: it could be a connection string given by mistake.</summary>
    internal string? Text(string connection, string? sql)
    {
        if (!Name.TryCreate(connection, out var name))
        {
            return null;
        }

        var query = Sql switch
        {
            ShowSql.Short when OneLine(sql) is { Length: > 0 } text => $" · {Cut(text, Chars)}",
            ShowSql.Full when Printable(sql) is { Length: > 0 } text => $"\n{Cut(text, FullChars)}",
            _ => "",
        };
        return $"▶ {name}{query}";
    }

    private static string OneLine(string? sql) =>
        string.Join(' ', Printable(sql).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Without control characters, which a terminal could obey.</summary>
    private static string Printable(string? sql) =>
        string.Concat((sql ?? "").ReplaceLineEndings("\n").Where(c => c is '\n' or '\t' || !char.IsControl(c))).Trim();

    private static string Cut(string text, int length)
    {
        if (text.Length <= length)
        {
            return text;
        }

        // Not in the middle of a character that takes two.
        return text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)].TrimEnd() + "…";
    }
}
