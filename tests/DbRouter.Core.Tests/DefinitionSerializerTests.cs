using System.Text;
using DbRouter.Core.Connections;
using DbRouter.Core.Names;

namespace DbRouter.Core.Tests;

public class DefinitionSerializerTests
{
    private const int CredentialManagerLimit = 2560;
    private const string Secret = "Server=example-host;Password=sentinel";

    private static ConnectionDefinition Definition(string connectionString = Secret, string? tenant = "clientA") => new()
    {
        Engine = Engine.SqlServer,
        Tenant = tenant is null ? null : Name.Create(tenant),
        Environment = Name.Create("dev"),
        ReadOnly = false,
        ConnectionString = connectionString,
    };

    private static (ConnectionDefinition? Definition, string? Reason) Read(string json)
    {
        DefinitionSerializer.TryDeserialize(Encoding.UTF8.GetBytes(json), out var definition, out var reason);
        return (definition, reason);
    }

    [Theory]
    [InlineData("clientA")]
    [InlineData(null)]
    public void Round_trips(string? tenant)
    {
        const string text = "Server=h\\i,1;Password=\"p;'á\\\";;";
        Assert.True(DefinitionSerializer.TrySerialize(Definition(text, tenant), CredentialManagerLimit, out var content));
        Assert.True(DefinitionSerializer.TryDeserialize(content, out var read, out _));

        Assert.Equal(Engine.SqlServer, read.Engine);
        Assert.Equal(tenant, read.Tenant?.Value);
        Assert.Equal("dev", read.Environment.Value);
        Assert.False(read.ReadOnly);
        Assert.Equal(text, read.ConnectionString);
    }

    [Theory]
    [InlineData("")]
    [InlineData(""","readOnly":null""")]
    [InlineData(""","readonly":false""")]
    public void Missing_read_only_means_read_only_and_missing_tenant_means_none(string extra)
    {
        var (definition, _) = Read($$"""{"formatVersion":1,"engine":"sqlserver","environment":"dev","connectionString":"x"{{extra}}}""");
        Assert.NotNull(definition);
        Assert.True(definition.ReadOnly);
        Assert.Null(definition.Tenant);
    }

    [Fact]
    public void Newer_version_is_reported_even_when_its_shape_changed()
    {
        var (definition, reason) = Read("""{"formatVersion":2,"engine":{"sentinel":1}}""");
        Assert.Null(definition);
        Assert.Equal("written by a newer version", reason);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("sentinel")]
    [InlineData("""{"formatVersion":0,"engine":"sqlserver","environment":"dev","connectionString":"sentinel"}""")]
    [InlineData("""{"engine":"sqlserver","environment":"dev","connectionString":"sentinel"}""")]
    [InlineData("""{"formatVersion":1,"engine":"sentinel","environment":"dev","connectionString":"x"}""")]
    [InlineData("""{"formatVersion":1,"engine":"sqlserver","environment":"sentinel x","connectionString":"x"}""")]
    [InlineData("""{"formatVersion":1,"engine":"sqlserver","tenant":"sentinel x","environment":"dev","connectionString":"x"}""")]
    [InlineData("""{"formatVersion":1,"engine":"sqlserver","environment":"dev"}""")]
    [InlineData("""{"formatVersion":1,"engine":"sqlserver","environment":"dev","readOnly":"false","connectionString":"sentinel"}""")]
    [InlineData("""{"formatVersion":1,"engine":"sqlserver","environment":"dev","readOnly":true,"readOnly":false,"connectionString":"sentinel"}""")]
    public void Anything_else_is_invalid_and_the_reason_never_quotes_it(string json)
    {
        var (definition, reason) = Read(json);
        Assert.Null(definition);
        Assert.NotNull(reason);
        Assert.DoesNotContain("sentinel", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Invalid_utf8_is_invalid()
    {
        byte[] content = [.. """{"formatVersion":1,"engine":"sqlserver","environment":"dev","connectionString":" """u8, 0xFF, 0xFE, .. "\"}"u8];
        Assert.False(DefinitionSerializer.TryDeserialize(content, out _, out _));
    }

    [Fact]
    public void Size_limit_applies_when_writing_but_not_when_reading()
    {
        var big = Definition("Server=" + new string('a', CredentialManagerLimit));
        Assert.False(DefinitionSerializer.TrySerialize(big, CredentialManagerLimit, out _));

        Assert.True(DefinitionSerializer.TrySerialize(big, int.MaxValue, out var content));
        Assert.True(DefinitionSerializer.TryDeserialize(content, out _, out _));

        Assert.True(DefinitionSerializer.TrySerialize(big, content.Length, out _));
        Assert.False(DefinitionSerializer.TrySerialize(big, content.Length - 1, out _));
    }
}
