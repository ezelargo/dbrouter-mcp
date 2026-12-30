using DbRouter.Core.Connections;
using DbRouter.Core.Names;
using DbRouter.Providers.SqlServer;

namespace DbRouter.Stores.AwsSecretsManager.Tests;

public class ProfileSecretDocumentTests
{
    private const string Secret = "Server=example-host;Password=sentinel";

    private static List<StoredConnection> Read(string? json, out string? problem)
    {
        var entries = ProfileSecretDocument.Read(Name.Create("companyA"), Name.Create("prod"), json, out problem);
        Assert.DoesNotContain("sentinel", problem ?? "", StringComparison.Ordinal);
        var reader = new EntryReader("DBRouter", [new SqlServerConnectionStringValidator()]);
        var read = entries.Select(reader.Read).ToList();
        Assert.All(read, c => Assert.DoesNotContain("sentinel", c.InvalidReason ?? "", StringComparison.Ordinal));
        return read;
    }

    private static StoredConnection One(string connection)
    {
        var read = Assert.Single(Read($$"""{"formatVersion":1,"connections":{"a":{{connection}} } }""", out var problem));
        Assert.Null(problem);
        return read;
    }

    [Fact]
    public void Reads_every_field_and_takes_the_environment_from_the_secret_name()
    {
        var definition = One(
            $$"""{"engine":"sqlserver","tenant":"clientA","environment":"dev","readOnly":false,"connectionString":"{{Secret}}"}""").Definition!;
        Assert.Equal(("clientA", "prod", false, Secret),
            (definition.Tenant!.Value, definition.Environment.Value, definition.ReadOnly, definition.ConnectionString));
    }

    [Fact]
    public void Tenant_is_optional_and_a_missing_flag_means_read_only()
    {
        var definition = One($$"""{"engine":"sqlserver","connectionString":"{{Secret}}"}""").Definition!;
        Assert.Null(definition.Tenant);
        Assert.True(definition.ReadOnly);
    }

    [Fact]
    public void There_is_no_size_limit_of_its_own() =>
        Assert.True(One($$"""{"engine":"sqlserver","connectionString":"{{Secret + new string('x', 5000)}}"}""").IsValid);

    [Theory]
    [InlineData("""{"engine":"other","connectionString":"sentinel"}""", "unknown engine")]
    [InlineData("""{"engine":"sqlserver","connectionString":"sentinel"}""", null)]
    [InlineData("""{"engine":"sqlserver"}""", "not a valid definition")]
    [InlineData("""{"engine":"sqlserver","tenant":"a b","connectionString":"sentinel"}""", "not a valid definition")]
    [InlineData("""{"engine":"sqlserver","readOnly":"no","connectionString":"sentinel"}""", "not a valid definition")]
    [InlineData("\"sentinel\"", "not a valid definition")]
    [InlineData("null", "not a valid definition")]
    public void A_wrong_connection_does_not_affect_the_others(string wrong, string? reason)
    {
        var read = Read(
            $$"""{"formatVersion":1,"connections":{"good":{"engine":"sqlserver","connectionString":"{{Secret}}"},"bad":{{wrong}} } }""", out _);
        Assert.True(read.Single(c => c.Target.ConnectionText == "good").IsValid);
        var bad = read.Single(c => c.Target.ConnectionText == "bad");
        Assert.False(bad.IsValid);
        Assert.Equal(reason ?? bad.InvalidReason, bad.InvalidReason);
    }

    [Fact]
    public void A_wrong_name_is_listed_as_invalid() => Assert.Equal(
        "not a valid connection name",
        Assert.Single(Read("""{"formatVersion":1,"connections":{"a b":{}}}""", out _)).InvalidReason);

    [Theory]
    [InlineData(null, "not a valid definition")]
    [InlineData("", "not a valid definition")]
    [InlineData("{ sentinel", "not a valid definition")]
    [InlineData("[]", "not a valid definition")]
    [InlineData("{}", "not a valid definition")]
    [InlineData("""{"formatVersion":1}""", "not a valid definition")]
    [InlineData("""{"formatVersion":"1","connections":{}}""", "not a valid definition")]
    [InlineData("""{"formatVersion":0,"connections":{}}""", "not a valid definition")]
    [InlineData("""{"formatVersion":1,"connections":[]}""", "not a valid definition")]
    [InlineData("""{"formatVersion":1,"connections":{"a":{},"a":{}}}""", "not a valid definition")]
    [InlineData("""{"formatVersion":1,"connections":{"a":{"readOnly":true,"readOnly":false}}}""", "not a valid definition")]
    [InlineData("""{"formatVersion":2,"other":1}""", "written by a newer version")]
    public void A_wrong_document_says_why(string? json, string reason)
    {
        Assert.Empty(Read(json, out var problem));
        Assert.Equal(reason, problem);
    }
}
