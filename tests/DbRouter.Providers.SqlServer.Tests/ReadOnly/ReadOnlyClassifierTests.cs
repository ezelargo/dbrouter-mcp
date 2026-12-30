using DbRouter.Core.Providers;

namespace DbRouter.Providers.SqlServer.Tests.ReadOnly;

public class ReadOnlyClassifierTests
{
    private static ReadOnlyCheck Check(string sql) => new SqlServerProvider().CheckReadOnly(sql);

    [Theory]
    [MemberData(nameof(ReadOnlyCases.Refused), MemberType = typeof(ReadOnlyCases))]
    public void Refuses(string sql) => Assert.False(Check(sql).Allowed);

    [Theory]
    [MemberData(nameof(ReadOnlyCases.Accepted), MemberType = typeof(ReadOnlyCases))]
    public void Accepts(string sql) => Assert.Null(Check(sql).Reason);

    [Theory]
    [InlineData("DELETE FROM t", "DELETE statement.")]
    [InlineData("DROP TABLE t", "DROP TABLE statement.")]
    [InlineData("SELECT 1 a INTO t", "SELECT INTO statement.")]
    [InlineData("EXEC dbo.do_it", "EXECUTE of procedure 'do_it'.")]
    [InlineData("SELECT NEXT VALUE FOR s", "NEXT VALUE FOR, which changes a sequence.")]
    [InlineData("SELECT 1\nGO", "GO batch separator.")]
    public void Says_what_was_refused(string sql, string reason) => Assert.Equal(reason, Check(sql).Reason);

    [Fact]
    public void Says_where_the_text_could_not_be_parsed() =>
        Assert.StartsWith("SQL that could not be parsed (line 2:", Check("SELECT 1\nFROM WHERE").Reason, StringComparison.Ordinal);

    public static TheoryData<string, string, string> Nested => new()
    {
        { "SELECT ", "(", "1" },
        { "", "SELECT(", "1" },
        { "SELECT ", "- ", "1" },
        { "SELECT 1", "+1", "" },
        { "SELECT 1 WHERE 1=1", " AND 1=1", "" },
        { "SELECT 1 WHERE ", "NOT ", "1=1" },
        { "SELECT ", "CASE WHEN 1=1 THEN ", "1" },
        { "SELECT 1", " UNION SELECT 1", "" },
        { "", "BEGIN ", "SELECT 1" },
        { "", "IF 1=1 ", "SELECT 1" },
        { "SELECT ", "ABS(", "1" },
        { "SELECT * FROM ", "(SELECT * FROM ", "t" },
    };

    // A stack overflow cannot be caught: it would end the test process, as it would the server.
    [Theory]
    [MemberData(nameof(Nested))]
    public void Survives_the_deepest_nesting_that_fits(string start, string repeated, string end)
    {
        var count = (ReadOnlyLimit - start.Length - end.Length) / repeated.Length;
        _ = Check(start + string.Concat(Enumerable.Repeat(repeated, count)) + end);

        // Balanced and just under the parenthesis limit, so the parser goes all the way down.
        const int allowed = 499;
        if (repeated.Contains('(', StringComparison.Ordinal))
        {
            _ = Check(start + string.Concat(Enumerable.Repeat(repeated, allowed)) + end + new string(')', allowed));
        }
    }

    private const int ReadOnlyLimit = 50_000;

    [Fact]
    public void Refuses_text_over_the_length_limit() =>
        Assert.StartsWith("request longer than", Check("SELECT 1" + new string(' ', ReadOnlyLimit)).Reason, StringComparison.Ordinal);
}
