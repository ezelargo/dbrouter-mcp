using DbRouter.Core.Queries;

namespace DbRouter.Core.Tests;

public class QueryOptionsTests
{
    [Fact]
    public void Defaults_are_the_documented_ones()
    {
        var options = new QueryOptions();
        Assert.Equal(
            (500, 30, 1_000, 32, 24, false),
            (options.MaxRows, options.TimeoutSeconds, options.MaxCellChars, options.MaxBinaryBytes, options.MaxConcurrency, options.LogSql));
    }

    [Theory]
    [InlineData(1, 100_000, nameof(QueryOptions.MaxRows))]
    [InlineData(1, 3_600, nameof(QueryOptions.TimeoutSeconds))]
    [InlineData(10, 1_000_000, nameof(QueryOptions.MaxCellChars))]
    [InlineData(0, 10_000, nameof(QueryOptions.MaxBinaryBytes))]
    [InlineData(1, 64, nameof(QueryOptions.MaxConcurrency))]
    public void Accepts_the_range_and_rejects_the_rest(int min, int max, string setting)
    {
        Assert.Equal(min, Set(setting, min));
        Assert.Equal(max, Set(setting, max));
        Assert.Throws<ArgumentOutOfRangeException>(() => Set(setting, min - 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Set(setting, max + 1));
    }

    private static int Set(string setting, int value) => setting switch
    {
        nameof(QueryOptions.MaxRows) => new QueryOptions { MaxRows = value }.MaxRows,
        nameof(QueryOptions.TimeoutSeconds) => new QueryOptions { TimeoutSeconds = value }.TimeoutSeconds,
        nameof(QueryOptions.MaxCellChars) => new QueryOptions { MaxCellChars = value }.MaxCellChars,
        nameof(QueryOptions.MaxBinaryBytes) => new QueryOptions { MaxBinaryBytes = value }.MaxBinaryBytes,
        _ => new QueryOptions { MaxConcurrency = value }.MaxConcurrency,
    };
}
