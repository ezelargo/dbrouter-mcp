using DbRouter.Core.Connections;
using DbRouter.Core.Names;
using DbRouter.Core.Routing;
using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace DbRouter.Providers.SqlServer.Tests.Infrastructure;

/// <summary>
/// One SQL Server in Docker for the whole run. Without Docker the tests are skipped. Set
/// DBROUTER_TEST_SQLSERVER_IMAGE to try another version.
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    private const string DefaultImage = "mcr.microsoft.com/mssql/server:2022-latest";

    // Only in memory; the container is removed at the end of the run.
    private readonly string _password = $"Aa1-{Guid.NewGuid():N}";
    private MsSqlContainer? _container;
    private string? _skipReason;

    public async ValueTask InitializeAsync()
    {
        var image = Environment.GetEnvironmentVariable("DBROUTER_TEST_SQLSERVER_IMAGE") ?? DefaultImage;
        try
        {
            _container = new MsSqlBuilder(image).WithPassword(_password).Build();
            await _container.StartAsync();
        }
        catch (Exception error) when (error.GetType().Name.StartsWith("DockerUnavailable", StringComparison.Ordinal))
        {
            _skipReason = "Docker is not available.";
        }
    }

    public ValueTask DisposeAsync() => _container?.DisposeAsync() ?? ValueTask.CompletedTask;

    /// <summary>Creates a database with a table, a procedure that writes and a sequence.</summary>
    public async Task<TestDatabase> CreateDatabaseAsync()
    {
        Assert.SkipWhen(_container is null || _skipReason is not null, _skipReason ?? "No container.");
        var name = "qs_" + Guid.NewGuid().ToString("N");
        var master = new SqlConnectionStringBuilder(_container!.GetConnectionString()) { TrustServerCertificate = true };
        await TestDatabase.RunAsync(master.ConnectionString, $"CREATE DATABASE {name}");
        var database = new TestDatabase(new SqlConnectionStringBuilder(master.ConnectionString) { InitialCatalog = name }.ConnectionString);
        await database.RunAsync(
            """
            CREATE TABLE dbo.qs_scratch (id int NOT NULL PRIMARY KEY, name nvarchar(50) NULL);
            INSERT INTO dbo.qs_scratch VALUES (1, N'one'), (2, N'two'), (3, NULL);
            CREATE SEQUENCE dbo.qs_sequence START WITH 1;
            """);
        await database.RunAsync("CREATE PROCEDURE dbo.qs_write AS DELETE FROM dbo.qs_scratch");
        return database;
    }
}

/// <summary>Shares the container among the test classes that need it.</summary>
[CollectionDefinition(Name)]
public sealed class SqlServerTests : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server";
}

/// <summary>A database of its own for one test class or test.</summary>
public sealed class TestDatabase(string connectionString)
{
    public string ConnectionString { get; } = connectionString;

    public RoutedConnection Connection(bool readOnly, string? connectionString = null) => new()
    {
        Profile = Name.Create("companyA"),
        Name = Name.Create("clientA_dev"),
        Engine = Engine.SqlServer,
        ReadOnly = readOnly,
        ConnectionString = connectionString ?? ConnectionString,
    };

    /// <summary>Everything the refused requests try to change, as one comparable text.</summary>
    public Task<string> SnapshotAsync() => ScalarAsync(
        """
        SELECT CONCAT(
            (SELECT * FROM dbo.qs_scratch ORDER BY id FOR JSON PATH, INCLUDE_NULL_VALUES), '|',
            (SELECT name, type, modify_date FROM sys.objects WHERE is_ms_shipped = 0 ORDER BY object_id FOR JSON PATH), '|',
            (SELECT CAST(current_value AS bigint) FROM sys.sequences WHERE name = 'qs_sequence'), '|',
            (SELECT COUNT(*) FROM sys.database_permissions), '|',
            (SELECT COUNT(*) FROM sys.database_principals), '|',
            (SELECT COUNT(*) FROM sys.database_role_members), '|',
            (SELECT COUNT(*) FROM sys.server_principals), '|',
            (SELECT COUNT(*) FROM sys.databases WHERE name = 'other'), '|',
            (SELECT is_read_only FROM sys.databases WHERE database_id = DB_ID()))
        """);

    public Task RunAsync(string sql) => RunAsync(ConnectionString, sql);

    public static async Task RunAsync(string connectionString, string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    public async Task<string> ScalarAsync(string sql)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new SqlCommand(sql, connection);
        return Convert.ToString(
            await command.ExecuteScalarAsync(TestContext.Current.CancellationToken),
            System.Globalization.CultureInfo.InvariantCulture) ?? "";
    }
}
