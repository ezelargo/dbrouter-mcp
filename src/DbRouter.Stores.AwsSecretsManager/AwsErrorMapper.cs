using System.Net.Http;
using System.Net.Sockets;
using Amazon.Runtime;

namespace DbRouter.Stores.AwsSecretsManager;

/// <summary>Turns failures of the AWS SDK into fixed messages. The SDK's own text is never shown.</summary>
internal static class AwsErrorMapper
{
    private static readonly HashSet<string> SessionCodes = new(StringComparer.Ordinal)
    {
        "ExpiredToken", "ExpiredTokenException", "InvalidClientTokenId", "InvalidGrantException",
        "UnauthorizedException", "UnrecognizedClientException",
    };

    private static readonly HashSet<string> DeniedCodes = new(StringComparer.Ordinal)
    {
        "AccessDenied", "AccessDeniedException", "ForbiddenException",
    };

    /// <param name="profile">The AWS profile in use; null for the default credentials.</param>
    /// <param name="secret">The secret being read; null when listing them.</param>
    public static AwsException Map(Exception error, string? profile, string? secret)
    {
        for (var current = error; current is not null; current = current.InnerException)
        {
            switch (current)
            {
                case AmazonNonRecoverableCredentialsException:
                case AmazonServiceException { ErrorCode: { } expired } when SessionCodes.Contains(expired):
                    return SessionExpired(profile);

                case AmazonServiceException { ErrorCode: { } denied } when DeniedCodes.Contains(denied):
                    return new AwsException(
                        AwsErrorKind.AccessDenied,
                        secret is null ? "Access denied to list the secrets in AWS." : $"Access denied to secret '{secret}'.");

                case AmazonServiceException { ErrorCode: "ResourceNotFoundException" }:
                    return SecretNotFound(secret ?? "");

                case HttpRequestException or SocketException or TimeoutException or OperationCanceledException:
                    return new AwsException(AwsErrorKind.Unreachable, "AWS could not be reached.");
            }
        }

        // Without a profile, the SDK says in this way that it found no credentials anywhere.
        if (profile is null && error is AmazonClientException)
        {
            return SessionExpired(null);
        }

        var code = (error as AmazonServiceException)?.ErrorCode;
        var detail = code is { Length: > 0 } && code.All(char.IsAsciiLetterOrDigit) ? code : error.GetType().Name;
        return new AwsException(AwsErrorKind.Other, $"The request to AWS failed ({detail}).");
    }

    public static AwsException SecretNotFound(string secret) =>
        new(AwsErrorKind.SecretNotFound, $"Secret '{secret}' was not found in AWS.");

    public static AwsException ProfileNotFound(string profile) =>
        new(AwsErrorKind.ProfileNotFound, $"AWS profile '{profile}' was not found in the AWS configuration, or is not complete.");

    public static AwsException NoRegion() =>
        new(AwsErrorKind.Other, "There is no AWS region. Set --aws-region, or a region in the AWS profile.");

    private static AwsException SessionExpired(string? profile)
    {
        if (profile is null)
        {
            return new AwsException(
                AwsErrorKind.SessionExpired, "There is no valid AWS session. Run: aws sso login (or set --aws-profile).");
        }

        var argument = profile.Contains(' ', StringComparison.Ordinal) ? $"\"{profile}\"" : profile;
        return new AwsException(
            AwsErrorKind.SessionExpired, $"AWS session expired for profile '{profile}'. Run: aws sso login --profile {argument}");
    }
}
