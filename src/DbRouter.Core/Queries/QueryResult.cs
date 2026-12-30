namespace DbRouter.Core.Queries;

/// <summary>Rows of one result set, already turned into text and cut to the limits.</summary>
/// <param name="Columns">Column names.</param>
/// <param name="Rows">One text per column.</param>
/// <param name="Truncated">Whether the row limit left rows out.</param>
public sealed record ResultSet(
    IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>> Rows, bool Truncated);

/// <summary>What a query returned.</summary>
/// <param name="ResultSets">Empty for statements that return no rows.</param>
/// <param name="RowsAffected">Null when the database reported no count.</param>
public sealed record QueryResult(IReadOnlyList<ResultSet> ResultSets, int? RowsAffected)
{
    /// <summary>Rows returned, or affected when there are none.</summary>
    public int RowCount => ResultSets.Count > 0 ? ResultSets.Sum(r => r.Rows.Count) : RowsAffected ?? 0;
}
