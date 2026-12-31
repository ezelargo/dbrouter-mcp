namespace DbRouter.Guard.Tests;

public class RulesTests
{
    /// <summary>The invented values are split with ~, so that the guard accepts this file.</summary>
    internal static string Join(string text) => text.Replace("~", "", StringComparison.Ordinal);

    [Theory]
    [InlineData(Rules.Password, "var pass~word = \"hunter2\";")]
    [InlineData(Rules.Password, "{\"Pass~word\": \"hunter2\"}")]
    [InlineData(Rules.Password, "{\\\"pass~word\\\":\\\"hunter2\\\"}")]
    [InlineData(Rules.Password, "tool --pass~word=hunter2")]
    [InlineData(Rules.Password, "Database=x; Pw~d = hunter2;")]
    [InlineData(Rules.Password, "DB_PASS~WORD='hunter2'")]
    [InlineData(Rules.Password, "<dbPass~word>hunter2</dbPassword>")]
    [InlineData(Rules.Password, "https:/~/user:hunter2@example-host/")]
    [InlineData(Rules.Password, "api_~key: 'abc123'")]
    [InlineData(Rules.ConnectionString, "Ser~ver=db01;Database=x")]
    [InlineData(Rules.ConnectionString, "Data Sour~ce=tcp:db01\\\\sql,1433;Initial Catalog=x")]
    [InlineData(Rules.ConnectionString, "Database=x;Ser~ver=db01")]
    [InlineData(Rules.ConnectionString, "Database=x;User I~d=app1")]
    [InlineData(Rules.ConnectionString, "main.abc.us-east-1.rds.ama~zonaws.com")]
    [InlineData(Rules.Network, "10.1.~2.3")]
    [InlineData(Rules.Network, "host 52.10.~20.30,1433")]
    [InlineData(Rules.Network, "192.168.~0.10:80")]
    [InlineData(Rules.Network, "fe80:~:1ff:fe23:4567:890a")]
    [InlineData(Rules.Token, "AK~IAABCDEFGHIJKLMNOP")]
    [InlineData(Rules.Token, "gh~p_abcdefghijklmnopqrstuvwxyz0123456789")]
    [InlineData(Rules.Token, "xo~xb-1234567890-abcdef")]
    [InlineData(Rules.Token, "ey~JhbGciOiJIUzI1.ey~JzdWIiOiIxMjM0")]
    [InlineData(Rules.PrivateKey, "-----BEGIN PRI~VATE KEY-----")]
    [InlineData(Rules.PrivateKey, "-----BEGIN RSA PRI~VATE KEY-----")]
    [InlineData(Rules.PrivateKey, "x = \"-----BEGIN OPENSSH PRI~VATE KEY-----\\n\"")]
    [InlineData(Rules.Account, "arn:aws:iam::9876~54321098:role/x")]
    [InlineData(Rules.Account, "AWS account 9876~54321098")]
    [InlineData(Rules.Account, "https://some~company.awsapps.com/start")]
    [InlineData(Rules.Email, "someone@some~company.com")]
    [InlineData(Rules.Email, "Co-Authored-By: X <x.y+z@~mail.some~company.co>")]
    [InlineData(Rules.Email, "mailto:a@b~c.io")]
    public void Recognizes(string kind, string line) => Assert.Contains(kind, Rules.Scan(Join(line), Approvals.Empty));

    [Theory]
    [InlineData("Password=...;User Id=...")]
    [InlineData("password: \"****\"")]
    [InlineData("Password=<your password>;")]
    [InlineData("Password=${DB_PASSWORD}")]
    [InlineData("MSSQL_PASSWORD=$PASSWORD")]
    [InlineData("var password = $\"Aa1-{Guid.NewGuid():N}\";")]
    [InlineData("string password = ReadPassword();")]
    [InlineData("if (password == \"\") return;")]
    [InlineData("PasswordChar = '*'")]
    [InlineData("the password: it is never shown")]
    [InlineData("secret => Show(\"x\")")]
    [InlineData("var server = new Server(options); var x = 1;")]
    [InlineData("server => server.Name")]
    [InlineData("Server=localhost,14333;Database=x")]
    [InlineData("Server=127.0.0.1,1;Database=x")]
    [InlineData("host = value")]
    [InlineData("<PackageVersion Include=\"X\" Version=\"4.1.100.1\" />")]
    [InlineData("127.0.0.1 0.0.0.0 255.255.255.255")]
    [InlineData("192.0.2.10 198.51.100.7 203.0.113.9")]
    [InlineData("1.2.3.4.5 and 300.1.1.1 and 1.2.3")]
    [InlineData("12:41:54 ::1 2001:db8::1 Foo::Bar")]
    [InlineData("AKIA and ghp_ and sk-1")]
    [InlineData("task-based-asynchronous-pattern-example")]
    [InlineData("-----BEGIN PUBLIC KEY-----")]
    [InlineData("-----BEGIN CERTIFICATE-----")]
    [InlineData("the private key is not here")]
    [InlineData("arn:aws:iam::123456789012:role/x")]
    [InlineData("account 111122223333")]
    [InlineData("202612311230")]
    [InlineData("x@example.com and noreply@github.com and 1+a@users.noreply.github.com")]
    [InlineData("@types/node and a@b and package@1.2.3")]
    [InlineData("noreply@anthropic.com")]
    public void Accepts(string line) => Assert.Empty(Rules.Scan(line, Approvals.Empty));

    [Fact]
    public void Plain_values_count_only_in_configuration_files()
    {
        var line = Join("db_pass~word: hunter2");
        Assert.Equal([Rules.Password], Rules.Scan(line, Approvals.Empty, "a/b.yml"));
        Assert.Equal([Rules.Password], Rules.Scan(line, Approvals.Empty, ".env.local"));
        Assert.Empty(Rules.Scan(line, Approvals.Empty, "README.md"));
    }

    [Fact]
    public void Only_the_exact_value_is_approved()
    {
        var approvals = Approvals.Parse("# note\nvalue sentinel\r\nvalue example-host\n");
        Assert.Empty(Rules.Scan(Join("Ser~ver=example-host;Pass~word=sentinel"), approvals));
        Assert.Equal([Rules.Password], Rules.Scan(Join("Ser~ver=example-host;Pass~word=sentinel2"), approvals));
        Assert.Equal([Rules.Password], Rules.Scan(Join("Pass~word=sentinel;Pass~word=other"), approvals));
    }

    [Fact]
    public void A_very_long_line_does_not_block_the_check()
    {
        var line = string.Concat(Enumerable.Repeat("password a:b@c. 1.2 server = x ", 20_000));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        _ = Rules.Scan(line, Approvals.Empty).ToList();
        Assert.InRange(watch.Elapsed.TotalSeconds, 0, 5);
    }
}
