using DbRouter.Cli.Mcp;
using DbRouter.Cli.Mcp.Management;
using DbRouter.Core.Names;

namespace DbRouter.Cli.Tests.Management;

public class ChangeRequestTests
{
    private static readonly ChangeRequest Full = new()
    {
        Action = ChangeAction.Replace,
        Profile = Name.Create("companyA"),
        Connection = Name.Create("clientA_dev"),
        Tenant = Name.Create("clientA"),
        Environment = Name.Create("dev"),
        Writable = true,
        DeadlineSeconds = 60,
    };

    [Fact]
    public void Survives_the_trip_on_one_line()
    {
        var removal = new ChangeRequest
        {
            Action = ChangeAction.Remove, Profile = Full.Profile, Connection = Full.Connection, DeadlineSeconds = 30,
        };
        foreach (var request in (ChangeRequest[])[Full, removal])
        {
            var json = request.ToJson();
            Assert.DoesNotContain('\n', json);
            Assert.True(ChangeRequest.TryParse(json, out var read));
            Assert.Equal(request, read);
        }
    }

    [Theory]
    [InlineData("\"companyA\"", "\"company:A\"")]
    [InlineData("\"clientA_dev\"", "\"a\\nb\"")]
    [InlineData("\"clientA\"", "\"\"")]
    [InlineData("\"dev\"", "null")]
    [InlineData("\"Replace\"", "\"Purge\"")]
    [InlineData("\"Replace\"", "1")]
    [InlineData("60", "0")]
    [InlineData("{", "{\"ConnectionString\":\"x\",")]
    public void Anything_unexpected_is_refused(string text, string replacement)
    {
        var json = Full.ToJson();
        Assert.Contains(text, json, StringComparison.Ordinal);
        Assert.False(ChangeRequest.TryParse(json.Replace(text, replacement, StringComparison.Ordinal), out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("not json")]
    public void What_is_not_a_message_means_a_closed_window(string? json)
    {
        Assert.False(ChangeRequest.TryParse(json, out _));
        Assert.Equal(new ChangeOutcome(ChangeResult.Closed), ChangeOutcome.Parse(json));
    }

    [Fact]
    public void Outcome_survives_the_trip()
    {
        var outcome = new ChangeOutcome(ChangeResult.Refused, "Line\none");
        Assert.DoesNotContain('\n', outcome.ToJson());
        Assert.Equal(outcome, ChangeOutcome.Parse(outcome.ToJson()));
    }

    // Codex reads the first 512 characters.
    [Fact]
    public void Server_instructions_are_short_enough()
    {
        Assert.InRange(McpServerHost.Instructions.Length, 1, 512);
        Assert.InRange(McpServerHost.ManagementInstructions.Length, 1, 512);
    }
}
