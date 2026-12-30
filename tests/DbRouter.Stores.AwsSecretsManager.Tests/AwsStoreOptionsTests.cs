namespace DbRouter.Stores.AwsSecretsManager.Tests;

public class AwsStoreOptionsTests
{
    [Fact]
    public void Defaults()
    {
        var options = new AwsStoreOptions();
        Assert.Equal((null, null, "dbrouter/", 300), (options.Profile, options.Region, options.SecretPrefix, options.RefreshSeconds));
        Assert.Equal((0, 86_400), (AwsStoreOptions.RefreshLimit.Min, AwsStoreOptions.RefreshLimit.Max));
    }

    [Theory]
    [InlineData("dbrouter/", true)]
    [InlineData("Team_1/db-router.v2/", true)]
    [InlineData("", false)]
    [InlineData("a b", false)]
    [InlineData("a*", false)]
    [InlineData("a:b", false)]
    [InlineData("ñ/", false)]
    public void Prefix_characters(string text, bool valid) => Assert.Equal(valid, AwsStoreOptions.IsValidPrefix(text));

    [Theory]
    [InlineData("team-prod", true)]
    [InlineData("My Team", true)]
    [InlineData("", false)]
    [InlineData("--flag", false)]
    [InlineData("a\"b", false)]
    [InlineData("a;b", false)]
    [InlineData("a$b", false)]
    [InlineData("a\nb", false)]
    public void Profile_can_be_shown_inside_a_command(string text, bool valid) =>
        Assert.Equal(valid, AwsStoreOptions.IsValidProfile(text));

    [Theory]
    [InlineData("us-east-1", true)]
    [InlineData("", false)]
    [InlineData("evil.example/", false)]
    public void Region_cannot_change_the_address(string text, bool valid) =>
        Assert.Equal(valid, AwsStoreOptions.IsValidRegion(text));
}
