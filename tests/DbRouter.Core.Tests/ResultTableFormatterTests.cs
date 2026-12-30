using DbRouter.Core.Queries;

namespace DbRouter.Core.Tests;

public class ResultTableFormatterTests
{
    private static readonly QueryOptions Options = new() { MaxRows = 2, MaxCellChars = 10, MaxBinaryBytes = 2 };

    private static string Format(int? affected, params ResultSet[] sets) =>
        ResultTableFormatter.Format(new QueryResult(sets, affected), Options);

    [Fact]
    public void Writes_the_table_of_the_original_server()
    {
        var text = Format(null, new ResultSet(["Id", "Description"], [["1", "NULL"], ["2", "twelve chars"]], false));
        Assert.Equal(
            """
            Id         | Description
            -----------+-------------
            1          | NULL
            2          | twelve chars

            (2 row(s) returned)
            """.ReplaceLineEndings("\n"),
            text);
    }

    [Fact]
    public void Says_when_there_is_nothing_to_show()
    {
        Assert.Equal("Query executed successfully. No rows returned.", Format(null, new ResultSet(["Id"], [], false)));
        Assert.Equal("Query executed successfully. Rows affected: 3", Format(3));
        Assert.Equal("Query executed successfully.", Format(null));
    }

    [Fact]
    public void Numbers_several_result_sets_and_adds_rows_affected()
    {
        Assert.Equal(
            """
            Result set 1:
            a
            ----------
            1

            (1 row(s) returned)

            Result set 2:
            Query executed successfully. No rows returned.

            Rows affected: 4
            """.ReplaceLineEndings("\n"),
            Format(4, new ResultSet(["a"], [["1"]], false), new ResultSet(["b"], [], false)));
    }

    [Theory]
    [InlineData(false, "(2 row(s) returned)\n(output truncated at 2 rows)")]
    [InlineData(true, "(2 row(s) returned)\n(output truncated at 2 rows; nothing after them was read)")]
    public void Says_when_the_row_limit_cut_the_result(bool stopped, string expected) =>
        Assert.EndsWith(
            expected,
            ResultTableFormatter.Format(
                new QueryResult([new ResultSet(["a"], [["1"], ["2"]], true)], null, stopped), Options),
            StringComparison.Ordinal);

    public static TheoryData<object?, string> Values => new()
    {
        { null, "NULL" },
        { DBNull.Value, "NULL" },
        { "0123456789", "0123456789" },
        { "0123456789x", "0123456789… (11 characters)" },
        { "012345678😀", "012345678… (11 characters)" },
        { new byte[] { 1, 255 }, "0x01FF" },
        { new byte[] { 1, 255, 3 }, "0x01FF… (3 bytes)" },
        { 1.5m, "1.5" },
        { true, "True" },
        { new DateTime(2026, 3, 4, 5, 6, 7, 80), "2026-03-04 05:06:07.08" },
        { new DateTime(2026, 3, 4), "2026-03-04 00:00:00" },
    };

    [Theory]
    [MemberData(nameof(Values))]
    public void Values_become_text_within_the_limits(object? value, string expected) =>
        Assert.Equal(expected, CellFormatter.Format(value, Options));
}
