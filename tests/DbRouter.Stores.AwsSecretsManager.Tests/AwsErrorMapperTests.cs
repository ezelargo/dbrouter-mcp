using System.Net.Http;
using Amazon.Runtime;

namespace DbRouter.Stores.AwsSecretsManager.Tests;

public class AwsErrorMapperTests
{
    private const string Sentinel = "sentinel detail of the request";

    private static AmazonServiceException Service(string code) => new(Sentinel) { ErrorCode = code };

    private static void AssertMaps(Exception error, string? profile, string? secret, string kind, string message)
    {
        // As it is, and wrapped by the SDK in another one.
        foreach (var thrown in (Exception[])[error, new InvalidOperationException(Sentinel, error)])
        {
            var mapped = AwsErrorMapper.Map(thrown, profile, secret);
            Assert.Equal((kind, message), (mapped.Kind.ToString(), mapped.Message));
            Assert.Null(mapped.InnerException);
        }
    }

    [Theory]
    [InlineData("team-dev", "AWS session expired for profile 'team-dev'. Run: aws sso login --profile team-dev")]
    [InlineData("My Team", "AWS session expired for profile 'My Team'. Run: aws sso login --profile \"My Team\"")]
    [InlineData(null, "There is no valid AWS session. Run: aws sso login (or set --aws-profile).")]
    public void An_expired_session_gives_the_command(string? profile, string message)
    {
        AssertMaps(new AmazonNonRecoverableCredentialsException(Sentinel), profile, "s", "SessionExpired", message);
        foreach (var code in (string[])["ExpiredTokenException", "UnrecognizedClientException", "UnauthorizedException"])
        {
            AssertMaps(Service(code), profile, "s", "SessionExpired", message);
        }
    }

    [Fact]
    public void No_credentials_at_all_is_a_missing_session()
    {
        Assert.Equal(AwsErrorKind.SessionExpired, AwsErrorMapper.Map(new AmazonClientException(Sentinel), null, "s").Kind);
        Assert.Equal(AwsErrorKind.Other, AwsErrorMapper.Map(new AmazonClientException(Sentinel), "p", "s").Kind);
    }

    [Fact]
    public void Each_failure_names_the_secret()
    {
        AssertMaps(Service("AccessDeniedException"), "p", "dbrouter/a/b", "AccessDenied", "Access denied to secret 'dbrouter/a/b'.");
        AssertMaps(Service("AccessDeniedException"), "p", null, "AccessDenied", "Access denied to list the secrets in AWS.");
        AssertMaps(Service("ResourceNotFoundException"), "p", "dbrouter/a/b", "SecretNotFound", "Secret 'dbrouter/a/b' was not found in AWS.");
        AssertMaps(new HttpRequestException(Sentinel), "p", "s", "Unreachable", "AWS could not be reached.");
        AssertMaps(new TaskCanceledException(Sentinel), "p", "s", "Unreachable", "AWS could not be reached.");
    }

    [Theory]
    [InlineData("ThrottlingException", "The request to AWS failed (ThrottlingException).")]
    [InlineData("sentinel code!", "The request to AWS failed (AmazonServiceException).")]
    [InlineData(null, "The request to AWS failed (AmazonServiceException).")]
    public void Anything_else_shows_only_its_code(string? code, string message) =>
        Assert.Equal(message, AwsErrorMapper.Map(Service(code!), "p", "s").Message);
}
