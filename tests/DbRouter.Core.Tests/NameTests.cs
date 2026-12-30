using DbRouter.Core.Names;

namespace DbRouter.Core.Tests;

public class NameTests
{
    [Theory]
    [InlineData("a")]
    [InlineData("clientA_dev")]
    [InlineData("clientA-online-production")]
    [InlineData("0-9_")]
    public void Accepts_allowed_characters_and_keeps_casing(string text)
    {
        Assert.True(Name.TryCreate(text, out var name));
        Assert.Equal(text, name.Value);
        Assert.Equal(text, name.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a b")]
    [InlineData(" a")]
    [InlineData("a\n")]
    [InlineData("a\0")]
    [InlineData("a:b")]
    [InlineData("a*")]
    [InlineData("a/b")]
    [InlineData("a.b")]
    [InlineData("client\u0410")] // Cyrillic A, looks like a Latin A
    [InlineData("caf\u00e9")]
    [InlineData("\u0661")] // Arabic-Indic digit one
    public void Rejects_everything_else(string? text)
    {
        Assert.False(Name.TryCreate(text, out var name));
        Assert.Null(name);
    }

    [Fact]
    public void Length_limit_is_64()
    {
        Assert.True(Name.TryCreate(new string('a', 64), out _));
        Assert.False(Name.TryCreate(new string('a', 65), out _));
    }

    [Fact]
    public void Compares_ignoring_case()
    {
        var a = Name.Create("clientA_dev");
        var b = Name.Create("CLIENTa_DEV");

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, Name.Create("clientA_prod"));
    }

    [Fact]
    public void Create_does_not_quote_the_rejected_text()
    {
        var error = Assert.Throws<ArgumentException>(() => Name.Create("Password=sentinel;"));
        Assert.DoesNotContain("sentinel", error.Message, StringComparison.Ordinal);
    }
}
