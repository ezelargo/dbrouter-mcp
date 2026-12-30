namespace DbRouter.Stores.AwsSecretsManager;

internal enum AwsErrorKind
{
    SessionExpired,
    ProfileNotFound,
    AccessDenied,
    SecretNotFound,
    Unreachable,
    Other,
}

/// <summary>An AWS failure with a message that is safe to show. Keeps no inner exception.</summary>
internal sealed class AwsException(AwsErrorKind kind, string message) : Exception(message)
{
    public AwsErrorKind Kind { get; } = kind;
}
