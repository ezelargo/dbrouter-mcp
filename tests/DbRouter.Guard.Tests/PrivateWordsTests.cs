using System.Text.Json;

namespace DbRouter.Guard.Tests;

public sealed class PrivateWordsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("dbrouter-guard-words-").FullName;

    private string List => Path.Combine(_folder, "words.txt");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private const string Table = """
        NAME          TENANT   ENGINE     ENV  ACCESS     SERVER                 DATABASE   STATUS
        acme_dev      acme     sqlserver  dev  read-only  tcp:db01\sql,1433      Acme Main  ok
        other_dev     -        sqlserver  dev  read-only  localhost,1            -          ok

        """;

    [Fact]
    public void Reads_the_names_of_the_table() => Assert.Equal(
        ["acme_dev", "other_dev", "acme", "db01", "localhost", "Acme Main"], ListSource.Parse(Table));

    [Fact]
    public void Missing_broken_or_old_lists_are_refused()
    {
        Assert.Contains("words refresh", Assert.Throws<GuardException>(() => PrivateWords.Load(List, [])).Message, StringComparison.Ordinal);
        Assert.True(PrivateWords.Create(List, []));
        Assert.False(PrivateWords.Create(List, []));
        Assert.Empty(PrivateWords.Load(List, []).Words);
        Assert.Contains("out of date", Assert.Throws<GuardException>(() => PrivateWords.Load(List, [new ListSource("dbrouter", [])])).Message, StringComparison.Ordinal);

        foreach (var text in new[] { "", "acme\n", "sources=none\n[manual]\n", "sources=none\nacme\n[manual]\n[ignored]\n[generated]\n" })
        {
            File.WriteAllText(List, text);
            Assert.Contains("not valid", Assert.Throws<GuardException>(() => PrivateWords.Load(List, [])).Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_list_that_cannot_be_read_is_refused_and_kept()
    {
        PrivateWords.Create(List, []);
        using var locked = new FileStream(List, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Contains("cannot be read", Assert.Throws<GuardException>(() => PrivateWords.Load(List, [])).Message, StringComparison.Ordinal);
        Assert.Throws<GuardException>(() => PrivateWords.Refresh(List, []));
    }

    [Fact]
    public void Refreshing_keeps_the_words_added_by_hand()
    {
        File.WriteAllText(List, "sources=none\n[manual]\nmine\n[ignored]\ngone\n[generated]\ngone\nold\n");
        Assert.Equal(["mine", "old"], PrivateWords.Load(List, []).Words);
        Assert.Equal(["mine"], PrivateWords.Refresh(List, []).Words);
        Assert.Equal(["mine"], PrivateWords.Load(List, []).Words);
    }

    [Fact]
    public void A_server_that_fails_leaves_the_list_as_it_was()
    {
        File.WriteAllText(List, "sources=none\n[manual]\n[ignored]\n[generated]\nold\n");
        var error = Assert.Throws<GuardException>(() => PrivateWords.Refresh(List, [new ListSource("dbrouter-missing", ["--profile", "acme"])]));
        Assert.DoesNotContain("acme", error.Message, StringComparison.Ordinal);
        Assert.Equal(["old"], PrivateWords.Load(List, []).Words);
    }

    [Fact]
    public void Finds_the_dbrouter_servers_of_claude()
    {
        var file = Path.Combine(_folder, ".claude.json");
        Assert.Empty(ListSource.FromClaude(file));
        object Server(string command, params string[] args) => new { command, args };
        File.WriteAllText(file, JsonSerializer.Serialize(new
        {
            mcpServers = new
            {
                a = Server("C:/x/dbrouter.exe", "serve", "--store", "aws", "--profile=acme", "--timeout", "9", "--env", "dev"),
                b = Server("npx", "serve", "--profile", "x"),
            },
            projects = new { p = new { mcpServers = new { c = Server("dbrouter", "serve", "--store", "windows", "--profile", "other") } }, q = new { } },
        }));
        var sources = ListSource.FromClaude(file);
        Assert.Equal(
            ["--store aws --profile acme --env dev", "--store windows --profile other"], sources.Select(s => string.Join(' ', s.Options)));
        Assert.NotEqual(ListSource.Fingerprint(sources), ListSource.Fingerprint([sources[0]]));

        File.WriteAllText(file, "{");
        Assert.Throws<GuardException>(() => ListSource.FromClaude(file));
    }
}
