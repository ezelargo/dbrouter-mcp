using DbRouter.Core.Connections;
using DbRouter.Core.Names;
using DbRouter.Core.Queries;
using DbRouter.Core.Routing;

namespace DbRouter.Providers.SqlServer.Tests;

public class SqlErrorMapperTests
{
    private static readonly RoutedConnection Connection = new()
    {
        Profile = Name.Create("companyA"),
        Name = Name.Create("clientA_dev"),
        Engine = Engine.SqlServer,
        ReadOnly = true,
        ConnectionString = "Server=example-host;User Id=sa;Password=s3cret.+",
    };

    private const string DriverText = "Login failed for user 'sa' on example-host with s3cret.+";

    [Theory]
    [InlineData(18456, 14, true, QueryErrorKind.LoginFailed)]
    [InlineData(4060, 11, true, QueryErrorKind.LoginFailed)]
    [InlineData(18456, 14, false, QueryErrorKind.DatabaseError)]
    [InlineData(53, 20, true, QueryErrorKind.Unreachable)]
    [InlineData(-2, 11, true, QueryErrorKind.Unreachable)]
    [InlineData(-2146893019, 20, true, QueryErrorKind.Unreachable)]
    [InlineData(99999, 10, true, QueryErrorKind.Unreachable)]
    [InlineData(-2, 11, false, QueryErrorKind.Timeout)]
    [InlineData(10054, 20, false, QueryErrorKind.Unreachable)]
    [InlineData(596, 21, false, QueryErrorKind.Unreachable)]
    public void Driver_text_is_never_repeated(int number, byte severity, bool connecting, QueryErrorKind kind)
    {
        var error = SqlErrorMapper.Map(number, severity, DriverText, Connection, connecting);
        Assert.Equal(kind, error.Kind);
        Assert.Contains("'clientA_dev'", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("example-host", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("s3cret", error.Message, StringComparison.Ordinal);
        Assert.Null(error.InnerException);
    }

    [Fact]
    public void Query_errors_keep_the_server_message_and_number()
    {
        var error = SqlErrorMapper.Map(208, 16, "Invalid object name 'sales'.", Connection, connecting: false);
        Assert.Equal(QueryErrorKind.DatabaseError, error.Kind);
        Assert.Equal("SQL error 208 on connection 'clientA_dev': Invalid object name 'sales'.", error.Message);
    }

    [Theory]
    [InlineData("User 'SA' used S3CRET.+ here", "User '***' used *** here")]
    [InlineData("pre-s3cret.+post", "pre-***post")]
    [InlineData("table sales, usage", "table sales, usage")]
    public void User_and_password_are_removed(string message, string expected) =>
        Assert.Equal(expected, SqlErrorMapper.Scrub(message, Connection.ConnectionString));

    [Fact]
    public void Windows_authentication_has_nothing_to_remove() =>
        Assert.Equal("a message", SqlErrorMapper.Scrub("a message", "Server=x;Integrated Security=true"));
}
