using System.Globalization;
using System.Text;

namespace DbRouter.Core.Queries;

/// <summary>Writes results as the plain-text table of the original single-database server.</summary>
public static class ResultTableFormatter
{
    private const int MinColumnWidth = 10;

    public static string Format(QueryResult result, QueryOptions options)
    {
        var text = new StringBuilder();
        if (result.ResultSets.Count == 0)
        {
            text.Append("Query executed successfully.");
            if (result.RowsAffected is { } affected)
            {
                text.Append(CultureInfo.InvariantCulture, $" Rows affected: {affected}");
            }

            return text.ToString();
        }

        for (var i = 0; i < result.ResultSets.Count; i++)
        {
            if (result.ResultSets.Count > 1)
            {
                text.Append(i == 0 ? "" : "\n").Append(CultureInfo.InvariantCulture, $"Result set {i + 1}:\n");
            }

            Append(text, result.ResultSets[i], options, result.Stopped);
        }

        if (result.RowsAffected is { } alsoAffected)
        {
            text.Append(CultureInfo.InvariantCulture, $"\nRows affected: {alsoAffected}\n");
        }

        return text.ToString().TrimEnd('\n');
    }

    private static void Append(StringBuilder text, ResultSet set, QueryOptions options, bool stopped)
    {
        if (set.Rows.Count == 0)
        {
            text.Append("Query executed successfully. No rows returned.\n");
            return;
        }

        var widths = set.Columns
            .Select((name, i) => Math.Max(MinColumnWidth, Math.Max(name.Length, set.Rows.Max(row => row[i].Length))))
            .ToArray();
        AppendRow(text, set.Columns, widths);
        text.AppendJoin("-+-", widths.Select(w => new string('-', w))).Append('\n');
        foreach (var row in set.Rows)
        {
            AppendRow(text, row, widths);
        }

        text.Append(CultureInfo.InvariantCulture, $"\n({set.Rows.Count} row(s) returned)\n");
        if (set.Truncated)
        {
            text.Append(CultureInfo.InvariantCulture, $"(output truncated at {options.MaxRows} rows{(stopped ? "; nothing after them was read" : "")})\n");
        }
    }

    private static void AppendRow(StringBuilder text, IReadOnlyList<string> cells, int[] widths) =>
        text.Append(string.Join(" | ", cells.Select((cell, i) => cell.PadRight(widths[i]))).TrimEnd(' ')).Append('\n');
}
