using DbRouter.Core.Connections;
using DbRouter.Core.Names;

namespace DbRouter.Core.Tests;

public class TargetNameTests
{
    [Theory]
    [InlineData("DBRouter")]
    [InlineData("DBRouterTest")]
    public void Formats_and_parses_back(string ns)
    {
        var text = TargetName.Format(ns, Name.Create("companyA"), Name.Create("clientA_dev"));
        Assert.Equal($"{ns}:companyA:clientA_dev", text);

        var target = TargetName.Parse(ns, text);
        Assert.Equal("companyA", target.Profile?.Value);
        Assert.Equal("clientA_dev", target.Connection?.Value);
        Assert.Equal(text, target.Text);
    }

    [Theory]
    [InlineData("DBRouter:")]
    [InlineData("DBRouter:companyA")]
    [InlineData("DBRouter::clientA_dev")]
    [InlineData("DBRouter:company A:clientA_dev")]
    public void Without_a_valid_profile_it_is_malformed(string text)
    {
        var target = TargetName.Parse("DBRouter", text);
        Assert.Null(target.Profile);
    }

    [Theory]
    [InlineData("DBRouter:companyA:", "")]
    [InlineData("DBRouter:companyA:a:b", "a:b")]
    [InlineData("DBRouter:companyA:a b", "a b")]
    public void Invalid_connection_part_keeps_the_profile(string text, string connection)
    {
        var target = TargetName.Parse("DBRouter", text);
        Assert.Equal("companyA", target.Profile?.Value);
        Assert.Null(target.Connection);
        Assert.Equal(connection, target.ConnectionText);
    }

    [Fact]
    public void One_namespace_does_not_contain_another()
    {
        Assert.False(TargetName.IsInNamespace("DBRouter", "DBRouterTest:companyA:clientA_dev"));
        Assert.True(TargetName.IsInNamespace("DBRouter", "dbrouter:companyA:clientA_dev"));
        Assert.Throws<ArgumentException>(() => TargetName.Parse("DBRouter", "Other:companyA:clientA_dev"));
    }
}
