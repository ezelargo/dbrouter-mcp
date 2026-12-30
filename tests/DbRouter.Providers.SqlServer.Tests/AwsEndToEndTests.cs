using System.Collections.Concurrent;
using DbRouter.Providers.SqlServer.Tests.Infrastructure;
using DbRouter.TestSupport.Aws;
using Microsoft.Data.SqlClient;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace DbRouter.Providers.SqlServer.Tests;

/// <summary>
/// The whole way: the real program reads its connections from an emulated AWS and queries a real
/// SQL Server with them.
/// </summary>
[Collection(SqlServerTests.Name)]
public sealed class AwsEndToEndTests(SqlServerFixture server) : IAsyncLifetime
{
    private static readonly string Program = Path.Combine(AppContext.BaseDirectory, "dbrouter.exe");

    private readonly MotoServer _aws = new();
    private readonly ConcurrentQueue<string> _log = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _aws.StartAsync();

    public ValueTask DisposeAsync() => _aws.DisposeAsync();

    private Task<McpClient> StartAsync() => McpClient.CreateAsync(
        new StdioClientTransport(new StdioClientTransportOptions
        {
            Command = Program,
            Arguments = ["serve", "--store", "aws", "--profile", "companyA", "--env", "dev"],
            EnvironmentVariables = _aws.Variables.ToDictionary(),
            StandardErrorLines = _log.Enqueue,
        }),
        cancellationToken: Token);

    private static async Task<string> CallAsync(McpClient client, string tool, params (string Name, object? Value)[] arguments)
    {
        var result = await client.CallToolAsync(tool, arguments.ToDictionary(a => a.Name, a => a.Value), cancellationToken: Token);
        return Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
    }

    [Fact]
    public async Task Queries_with_a_connection_from_aws_and_follows_a_changed_password()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Starts dbrouter.exe.");
        Assert.SkipWhen(_aws.SkipReason is not null, _aws.SkipReason ?? "");
        var database = await server.CreateDatabaseAsync();

        // A login of its own, so that its password can change. Only in this container.
        var login = "qs_" + Guid.NewGuid().ToString("N");
        var (first, second) = ($"Aa1-{Guid.NewGuid():N}", $"Bb2-{Guid.NewGuid():N}");
        await database.RunAsync($"CREATE LOGIN {login} WITH PASSWORD = '{first}'");
        await database.RunAsync($"CREATE USER {login} FOR LOGIN {login}; ALTER ROLE db_owner ADD MEMBER {login}");
        string Document(string password) => FakeSecretsClient.Document(
            new SqlConnectionStringBuilder(database.ConnectionString) { UserID = login, Password = password }.ConnectionString,
            "a_dev:clientA",
            "b_dev");
        await _aws.CreateAsync("dbrouter/companyA/dev", Document(first));

        await using var client = await StartAsync();
        Assert.Contains("a_dev", await CallAsync(client, "list_connections"), StringComparison.Ordinal);

        // The server already holds the first password, for five minutes, and has not connected yet.
        await database.RunAsync($"ALTER LOGIN {login} WITH PASSWORD = '{second}'");
        await _aws.ChangeAsync("dbrouter/companyA/dev", Document(second));

        var rows = await CallAsync(
            client, "execute_sql", ("connection", "a_dev"), ("sql", "SELECT name FROM qs_scratch WHERE id = 1"));
        Assert.Contains("one", rows, StringComparison.Ordinal);
        Assert.Contains("qs_scratch", await CallAsync(client, "list_tables", ("connection", "a_dev")), StringComparison.Ordinal);

        const string delete = "DELETE FROM qs_scratch WHERE id = 1";
        Assert.Contains(
            "is read-only", await CallAsync(client, "execute_sql", ("connection", "a_dev"), ("sql", delete)), StringComparison.Ordinal);
        Assert.Equal("3", await database.ScalarAsync("SELECT COUNT(*) FROM qs_scratch"));
        await CallAsync(client, "execute_sql", ("connection", "b_dev"), ("sql", delete));
        Assert.Equal("2", await database.ScalarAsync("SELECT COUNT(*) FROM qs_scratch"));

        // Now the password changes in the database but not in AWS.
        await using var other = await StartAsync();
        await database.RunAsync($"ALTER LOGIN {login} WITH PASSWORD = '{first}'");
        Assert.StartsWith(
            "Login failed for connection 'a_dev'",
            await CallAsync(other, "execute_sql", ("connection", "a_dev"), ("sql", "SELECT 1")),
            StringComparison.Ordinal);

        var log = string.Join('\n', _log);
        Assert.All((string[])[first, second, login], secret => Assert.DoesNotContain(secret, log, StringComparison.Ordinal));
    }
}
