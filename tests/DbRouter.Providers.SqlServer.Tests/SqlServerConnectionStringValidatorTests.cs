namespace DbRouter.Providers.SqlServer.Tests;

public class SqlServerConnectionStringValidatorTests
{
    private readonly SqlServerConnectionStringValidator _validator = new();

    [Theory]
    [InlineData("Server=example-host;Database=clientA;User Id=app;Password=x", "example-host", "clientA", "app")]
    [InlineData("Data Source=example-host;Initial Catalog=clientA;UID=app;PWD=x", "example-host", "clientA", "app")]
    [InlineData("Address=example-host;Integrated Security=true", "example-host", "", "")]
    // Shapes found in existing agent configurations: instance and port, doubled separator.
    [InlineData(@"Server=example-host\INST,1433;Database=clientA;User Id=app;Password=x;;TrustServerCertificate=true;", @"example-host\INST,1433", "clientA", "app")]
    [InlineData("Server=example-host;Password=\"a;b'c\";User Id=app", "example-host", "", "app")]
    public void Reads_server_database_and_user(string text, string server, string database, string user)
    {
        // example-host does not resolve: an attempt to connect would fail or take long.
        Assert.True(_validator.TryValidate(text, out var target, out var reason));
        Assert.Null(reason);
        Assert.Equal(server, target.Server);
        Assert.Equal(database, target.Database);
        Assert.Equal(user, target.UserName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Database=clientA")]
    [InlineData("Server=;Database=clientA")]
    [InlineData("Server= ;Password=sentinel")]
    public void Requires_a_server(string text) => AssertRejected(text, SqlServerConnectionStringValidator.NoServer);

    [Theory]
    [InlineData("sentinel")]
    [InlineData("Server=example-host;sentinel=1")]
    [InlineData("Server=example-host;Connect Timeout=sentinel")]
    [InlineData("Server=example-host;Encrypt=sentinel")]
    [InlineData("Server=example-host;Password=\"sentinel")]
    [InlineData("Server=example-host;Connect Timeout=99999999999999")]
    public void Rejects_garbage_with_a_fixed_text(string text) =>
        AssertRejected(text, SqlServerConnectionStringValidator.Unreadable);

    private void AssertRejected(string text, string expected)
    {
        Assert.False(_validator.TryValidate(text, out var target, out var reason));
        Assert.Null(target);
        Assert.Equal(expected, reason);
    }
}
