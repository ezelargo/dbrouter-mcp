using System.Diagnostics.CodeAnalysis;
using System.Text;
using DbRouter.Core.Connections;
using DbRouter.Core.Engines;
using DbRouter.Core.Stores;

namespace DbRouter.Core.Tests;

public class EntryReaderTests
{
    private const string Valid =
        """{"formatVersion":1,"engine":"sqlserver","environment":"dev","connectionString":"good"}""";

    private readonly EntryReader _reader = new("DBRouter", [new FakeValidator()]);

    private StoredConnection Read(string target, string content) =>
        _reader.Read(new RawEntry(target, Encoding.UTF8.GetBytes(content)));

    [Fact]
    public void Valid_entry()
    {
        var entry = Read("DBRouter:companyA:clientA_dev", Valid);

        Assert.True(entry.IsValid);
        Assert.False(entry.IsMalformed);
        Assert.Equal("clientA_dev", entry.Name?.Value);
        Assert.Equal("dev", entry.Definition?.Environment.Value);
        Assert.Equal("example-host", entry.ServerTarget?.Server);
    }

    [Fact]
    public void Malformed_target_belongs_to_no_profile()
    {
        var entry = Read("DBRouter:companyA", Valid);
        Assert.False(entry.IsValid);
        Assert.True(entry.IsMalformed);
    }

    [Theory]
    [InlineData("DBRouter:companyA:a b", Valid, "not a valid connection name")]
    [InlineData("DBRouter:companyA:a", "sentinel", "not a valid definition")]
    [InlineData("DBRouter:companyA:a", """{"formatVersion":9}""", "written by a newer version")]
    [InlineData("DBRouter:companyA:a", """{"formatVersion":1,"engine":"sqlserver","environment":"dev","connectionString":"sentinel"}""", "bad string")]
    public void Invalid_entry_keeps_its_profile_and_gives_a_safe_reason(string target, string content, string reason)
    {
        var entry = Read(target, content);
        Assert.False(entry.IsValid);
        Assert.False(entry.IsMalformed);
        Assert.Null(entry.Definition);
        Assert.Equal(reason, entry.InvalidReason);
    }

    [Fact]
    public void Engine_without_a_validator_is_invalid()
    {
        var entry = new EntryReader("DBRouter", []).Read(
            new RawEntry("DBRouter:companyA:a", Encoding.UTF8.GetBytes(Valid)));
        Assert.Equal("unknown engine", entry.InvalidReason);
    }

    private sealed class FakeValidator : IEngineValidator
    {
        public Engine Engine => Engine.SqlServer;

        public bool TryValidate(
            string connectionString,
            [NotNullWhen(true)] out ConnectionTarget? target,
            [NotNullWhen(false)] out string? reason)
        {
            var ok = connectionString == "good";
            target = ok ? new ConnectionTarget("example-host", "", "") : null;
            reason = ok ? null : "bad string";
            return ok;
        }
    }
}
