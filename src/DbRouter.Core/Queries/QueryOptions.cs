namespace DbRouter.Core.Queries;

/// <summary>A numeric setting with its default and the range that makes sense for it.</summary>
public sealed record Limit(int Default, int Min, int Max)
{
    public bool Accepts(int value) => value >= Min && value <= Max;

    internal int Check(int value, string name) =>
        Accepts(value) ? value : throw new ArgumentOutOfRangeException(name, $"Must be from {Min} to {Max}.");
}

/// <summary>Limits applied to every tool call. Each one is a configuration setting.</summary>
public sealed record QueryOptions
{
    public static readonly Limit MaxRowsLimit = new(500, 1, 100_000);
    public static readonly Limit TimeoutLimit = new(30, 1, 3_600);
    public static readonly Limit MaxCellCharsLimit = new(1_000, 10, 1_000_000);
    public static readonly Limit MaxBinaryBytesLimit = new(32, 0, 10_000);
    public static readonly Limit MaxConcurrencyLimit = new(24, 1, 64);

    private readonly int _maxRows = MaxRowsLimit.Default;
    private readonly int _timeoutSeconds = TimeoutLimit.Default;
    private readonly int _maxCellChars = MaxCellCharsLimit.Default;
    private readonly int _maxBinaryBytes = MaxBinaryBytesLimit.Default;
    private readonly int _maxConcurrency = MaxConcurrencyLimit.Default;

    /// <summary>Rows returned per result set.</summary>
    public int MaxRows
    {
        get => _maxRows;
        init => _maxRows = MaxRowsLimit.Check(value, nameof(MaxRows));
    }

    /// <summary>Seconds per tool call, waiting for a turn included.</summary>
    public int TimeoutSeconds
    {
        get => _timeoutSeconds;
        init => _timeoutSeconds = TimeoutLimit.Check(value, nameof(TimeoutSeconds));
    }

    /// <summary>Characters shown per value.</summary>
    public int MaxCellChars
    {
        get => _maxCellChars;
        init => _maxCellChars = MaxCellCharsLimit.Check(value, nameof(MaxCellChars));
    }

    /// <summary>Bytes shown per binary value.</summary>
    public int MaxBinaryBytes
    {
        get => _maxBinaryBytes;
        init => _maxBinaryBytes = MaxBinaryBytesLimit.Check(value, nameof(MaxBinaryBytes));
    }

    /// <summary>Tool calls running at the same time; the rest wait.</summary>
    public int MaxConcurrency
    {
        get => _maxConcurrency;
        init => _maxConcurrency = MaxConcurrencyLimit.Check(value, nameof(MaxConcurrency));
    }

    /// <summary>Whether the SQL text goes to the log.</summary>
    public bool LogSql { get; init; }
}
