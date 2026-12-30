using System.Collections.Concurrent;
using System.Diagnostics;
using DbRouter.TestSupport.Aws;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace DbRouter.Cli.Tests.Aws;

public sealed class MotoFixture : IAsyncLifetime
{
    public MotoServer Server { get; } = new();

    public async ValueTask InitializeAsync() => await Server.StartAsync();

    public ValueTask DisposeAsync() => Server.DisposeAsync();
}

/// <summary>The real program and the real AWS SDK against an emulated AWS.</summary>
public sealed class AwsServeProcessTests(MotoFixture moto) : IClassFixture<MotoFixture>
{
    // To a port where nobody listens: a query that gets this far fails to connect.
    private const string Secret =
        "Server=127.0.0.1,1;User Id=sentinelUser;Password=sentinelPass;Application Name=sentinelApp;Connect Timeout=1";

    private static readonly string Program = Path.Combine(AppContext.BaseDirectory, "dbrouter.exe");

    private readonly string _profile = "company" + Guid.NewGuid().ToString("N");
    private readonly ConcurrentQueue<string> _log = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task GivenAsync()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Looks at Windows Credential Manager.");
        Assert.SkipWhen(moto.Server.SkipReason is not null, moto.Server.SkipReason ?? "");
        await moto.Server.CreateAsync($"dbrouter/{_profile}/prod", FakeSecretsClient.Document(Secret, "a_prod:clientA", "b_prod:clientB"));
        await moto.Server.CreateAsync($"dbrouter/{_profile}/dev", FakeSecretsClient.Document(Secret, "a_dev"));
    }

    private Task<McpClient> StartAsync(IReadOnlyDictionary<string, string?>? variables = null, params string[] options)
    {
        var all = new Dictionary<string, string?>(moto.Server.Variables);
        foreach (var (name, value) in variables ?? new Dictionary<string, string?>())
        {
            all[name] = value;
        }

        return McpClient.CreateAsync(
            new StdioClientTransport(new StdioClientTransportOptions
            {
                Command = Program,
                Arguments = ["serve", "--store", "aws", "--profile", _profile, .. options],
                EnvironmentVariables = all,
                StandardErrorLines = _log.Enqueue,
            }),
            cancellationToken: Token);
    }

    private async Task<string> CallAsync(McpClient client, string tool, params (string Name, object? Value)[] arguments)
    {
        var result = await client.CallToolAsync(tool, arguments.ToDictionary(a => a.Name, a => a.Value), cancellationToken: Token);
        var text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        Assert.DoesNotContain("sentinel", text + string.Concat(_log), StringComparison.OrdinalIgnoreCase);
        return text;
    }

    private static async Task<string> StoredInWindowsAsync()
    {
        using var process = System.Diagnostics.Process.Start(
            new ProcessStartInfo("cmdkey", "/list") { RedirectStandardOutput = true })!;
        return await process.StandardOutput.ReadToEndAsync(Token);
    }

    [Fact]
    public async Task Serves_a_profile_from_aws_and_leaves_nothing_behind()
    {
        await GivenAsync();
        await using var client = await StartAsync(null, "--env", "prod");
        Assert.Equal(4, (await client.ListToolsAsync(cancellationToken: Token)).Count);

        var list = await CallAsync(client, "list_connections");
        Assert.Contains("a_prod  clientA  sqlserver  prod  read-only  yes", list, StringComparison.Ordinal);
        Assert.DoesNotContain("a_dev", list, StringComparison.Ordinal);
        Assert.DoesNotContain("b_prod", await CallAsync(client, "list_connections", ("tenant", "clientA")), StringComparison.Ordinal);

        Assert.StartsWith("Could not connect", await CallAsync(client, "list_tables", ("connection", "a_prod")), StringComparison.Ordinal);
        Assert.Equal(
            "Connection 'a_prod' is read-only. Refused: DELETE statement.",
            await CallAsync(client, "execute_sql", ("connection", "a_prod"), ("sql", "DELETE FROM t")));

        Assert.DoesNotContain(_profile, await StoredInWindowsAsync(), StringComparison.OrdinalIgnoreCase);

        // Nothing written by this program while it ran.
        var recent = new DirectoryInfo(Path.GetTempPath()).EnumerateFiles()
            .Where(f => f.LastWriteTimeUtc > DateTime.UtcNow.AddMinutes(-1) && f.Length < 1_000_000);
        foreach (var file in recent)
        {
            try
            {
                Assert.DoesNotContain("sentinelPass", await File.ReadAllTextAsync(file.FullName, Token), StringComparison.Ordinal);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // In use by another program, so it is not ours.
            }
        }
    }

    [Fact]
    public async Task Without_an_environment_serves_them_all()
    {
        await GivenAsync();
        await using var client = await StartAsync();
        var list = await CallAsync(client, "list_connections");
        Assert.All((string[])["a_dev", "a_prod", "b_prod"], name => Assert.Contains(name, list, StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_expired_session_gives_the_command_and_a_new_one_works_without_a_restart()
    {
        await GivenAsync();
        var configuration = Path.Combine(AppContext.BaseDirectory, $"aws-{_profile}");
        try
        {
            // A profile that never signed in: its address belongs to nobody.
            await File.WriteAllTextAsync(
                configuration,
                $"""
                [profile team]
                sso_start_url = https://{_profile}.example/start
                sso_region = us-east-1
                sso_account_id = 111122223333
                sso_role_name = ReadOnly
                region = us-east-1
                """,
                Token);
            await using var client = await StartAsync(
                new Dictionary<string, string?> { ["AWS_CONFIG_FILE"] = configuration }, "--env", "prod", "--aws-profile", "team");

            const string expired = "AWS session expired for profile 'team'. Run: aws sso login --profile team";
            Assert.Equal(expired, await CallAsync(client, "list_connections"));
            Assert.Equal(expired, await CallAsync(client, "execute_sql", ("connection", "a_prod"), ("sql", "SELECT 1")));
            Assert.Equal(expired, await CallAsync(client, "list_schemas", ("connection", "a_prod")));
            Assert.Equal(expired, await CallAsync(client, "list_tables", ("connection", "a_prod")));

            await File.WriteAllTextAsync(
                configuration, "[profile team]\naws_access_key_id = fake\naws_secret_access_key = fake\nregion = us-east-1\n", Token);
            Assert.Contains("a_prod", await CallAsync(client, "list_connections"), StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(configuration);
        }
    }

    [Theory]
    [InlineData("missing", null, "AWS profile 'missing' was not found in the AWS configuration, or is not complete.")]
    [InlineData(null, "http://127.0.0.1:1", "AWS could not be reached.")]
    public async Task Other_failures_have_their_own_message(string? awsProfile, string? endpoint, string message)
    {
        await GivenAsync();
        await using var client = await StartAsync(
            endpoint is null ? null : new Dictionary<string, string?> { ["AWS_ENDPOINT_URL_SECRETS_MANAGER"] = endpoint },
            awsProfile is null ? [] : ["--aws-profile", awsProfile]);
        Assert.Equal(message, await CallAsync(client, "list_connections"));
    }
}
