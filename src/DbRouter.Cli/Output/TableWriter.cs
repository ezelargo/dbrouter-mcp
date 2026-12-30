using System.Globalization;

namespace DbRouter.Cli.Output;

/// <summary>Writes aligned plain-text columns.</summary>
public static class TableWriter
{
    private const string Gap = "  ";

    public static void Write(TextWriter output, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows)
    {
        List<string[]> lines = [[.. headers], .. rows.Select(row => row.Select(Clean).ToArray())];
        var widths = Enumerable.Range(0, headers.Count).Select(i => lines.Max(line => line[i].Length)).ToArray();
        foreach (var line in lines)
        {
            output.WriteLine(string.Join(Gap, line.Select((cell, i) => cell.PadRight(widths[i]))).TrimEnd());
        }
    }

    /// <summary>
    /// Entries can be written by other programs, so control and invisible formatting characters,
    /// which could disguise the output in a terminal, are replaced.
    /// </summary>
    public static string Clean(string text) =>
        string.Concat(text.Select(c =>
            char.GetUnicodeCategory(c) is UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator ? '?' : c));
}
