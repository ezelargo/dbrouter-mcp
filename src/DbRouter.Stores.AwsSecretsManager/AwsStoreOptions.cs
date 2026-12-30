using DbRouter.Core.Queries;

namespace DbRouter.Stores.AwsSecretsManager;

/// <summary>Where and how to read the secrets. Holds nothing secret.</summary>
public sealed record AwsStoreOptions
{
    public const string DefaultPrefix = "dbrouter/";

    public static readonly Limit RefreshLimit = new(300, 0, 86_400);

    /// <summary>A profile of the AWS configuration; null for the default AWS credentials.</summary>
    public string? Profile { get; init; }

    /// <summary>Null for the region of the AWS profile.</summary>
    public string? Region { get; init; }

    public string SecretPrefix { get; init; } = DefaultPrefix;

    /// <summary>How long what was read is used; 0 reads on every call.</summary>
    public int RefreshSeconds { get; init; } = RefreshLimit.Default;

    // It is shown inside a command to copy, so nothing that a shell could understand.
    public static bool IsValidProfile(string text) =>
        text.Length is > 0 and <= 128 && text[0] != '-' && text.All(c => char.IsLetterOrDigit(c) || "_-.@+/ ".Contains(c));

    public static bool IsValidRegion(string text) =>
        text.Length is > 0 and <= 64 && text.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    public static bool IsValidPrefix(string text) =>
        text.Length is > 0 and <= 256 && text.All(c => char.IsAsciiLetterOrDigit(c) || "/_-.".Contains(c));
}
