namespace DbRouter.Guard;

/// <summary>Where a problem is and of what kind. It never has the value.</summary>
internal sealed record Finding(string Where, int? Line, string Kind, string Fix)
{
    public override string ToString() => $"{Where}{(Line is { } line ? $":{line}" : "")}: {Kind}. {Fix}";
}

/// <summary>Something the guard cannot check, so it refuses. The message holds nothing private.</summary>
internal sealed class GuardException(string message) : Exception(message);
