using DbRouter.Core.Connections;
using DbRouter.Core.Engines;
using DbRouter.Core.Names;
using DbRouter.Core.Queries;
using DbRouter.Core.Routing;
using DbRouter.Core.Stores;
using DbRouter.TestSupport;

namespace DbRouter.Core.Tests;

public class ConnectionCatalogTests
{
    private readonly InMemoryConnectionStore _store = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private void Given(string name, string environment, bool readOnly = true, string profile = "companyA") =>
        _store.AddRaw(
            $"DBRouter:{profile}:{name}",
            $$"""{"formatVersion":1,"engine":"sqlserver","environment":"{{environment}}","readOnly":{{(readOnly ? "true" : "false")}},"connectionString":"sentinel"}""");

    private ConnectionCatalog Catalog(string? environment = null, bool readOnlyInstance = false, IConnectionSource? source = null) =>
        new(source ?? _store, [new AnyValidator()], Name.Create("companyA"), environment is null ? null : Name.Create(environment), readOnlyInstance);

    private static async Task<QueryException> FailsAsync(ConnectionCatalog catalog, string? name)
    {
        var error = await Assert.ThrowsAsync<QueryException>(() => catalog.GetAsync(name, Token));
        Assert.DoesNotContain("sentinel", error.Message, StringComparison.Ordinal);
        return error;
    }

    [Fact]
    public async Task Serves_only_its_profile_and_sees_changes_at_once()
    {
        var catalog = Catalog();
        Given("b", "dev");
        Given("other", "dev", profile: "companyB");
        Assert.Equal(["b"], (await catalog.ListAsync(Token)).Select(c => c.Name));

        Given("a", "dev");
        Assert.Equal(["a", "b"], (await catalog.ListAsync(Token)).Select(c => c.Name));

        await _store.DeleteAsync("DBRouter:companyA:b", Token);
        Assert.Equal(QueryErrorKind.UnknownConnection, (await FailsAsync(catalog, "b")).Kind);
        Assert.Equal(QueryErrorKind.UnknownConnection, (await FailsAsync(catalog, "other")).Kind);
    }

    [Fact]
    public async Task Environment_filter_hides_the_rest_and_reaches_the_source()
    {
        Given("a_dev", "dev");
        Given("a_prod", "prod");
        var source = new RecordingSource(_store);
        var catalog = Catalog("PROD", source: source);

        Assert.Equal(["a_prod"], (await catalog.ListAsync(Token)).Select(c => c.Name));
        Assert.Equal("PROD", source.Environment?.Value);
        Assert.Equal(
            "Connection 'a_dev' does not exist here. Valid names: a_prod", (await FailsAsync(catalog, "a_dev")).Message);
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    public async Task Read_only_instance_wins_over_the_stored_flag(bool instance, bool stored, bool effective)
    {
        Given("a", "dev", stored);
        var catalog = Catalog(readOnlyInstance: instance);
        Assert.Equal(effective, (await catalog.ListAsync(Token)).Single().ReadOnly);
        Assert.Equal(effective, (await catalog.GetAsync("A", Token)).ReadOnly);
    }

    [Fact]
    public async Task Missing_flag_means_read_only()
    {
        _store.AddRaw("DBRouter:companyA:a", """{"formatVersion":1,"engine":"sqlserver","environment":"dev","connectionString":"x"}""");
        Assert.True((await Catalog().GetAsync("a", Token)).ReadOnly);
    }

    [Fact]
    public async Task Invalid_entries_are_listed_but_cannot_be_used()
    {
        Given("good", "dev");
        _store.AddRaw("DBRouter:companyA:bad", "sentinel");

        var bad = (await Catalog("dev").ListAsync(Token)).Single(c => c.Name == "bad");
        Assert.Equal((null, "not a valid definition"), (bad.ReadOnly, bad.UnavailableReason));

        var error = await FailsAsync(Catalog(), "bad");
        Assert.Equal(QueryErrorKind.UnavailableConnection, error.Kind);
        Assert.Equal("Connection 'bad' is not available: not a valid definition", error.Message);
        Assert.EndsWith("Valid names: good", (await FailsAsync(Catalog(), "x")).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Server=x;Password=sentinel")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Text_that_is_not_a_name_is_not_repeated(string? name)
    {
        Given("a", "dev");
        Assert.Equal("That is not a connection name. Valid names: a", (await FailsAsync(Catalog(), name)).Message);
    }

    [Fact]
    public async Task Empty_profile_says_how_to_add_a_connection()
    {
        Assert.Empty(await Catalog().ListAsync(Token));
        Assert.Equal(
            "No connections in profile 'companyA'. Add one with: dbrouter connections add <name> --profile companyA --env <env>",
            (await FailsAsync(Catalog(), "a")).Message);
        Assert.Contains("for environment 'prod'. ", Catalog("prod").EmptyHint, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Store_failure_keeps_its_safe_message()
    {
        _store.Failure = "Could not read the store.";
        var error = await FailsAsync(Catalog(), "a");
        Assert.Equal((QueryErrorKind.StoreError, "Could not read the store."), (error.Kind, error.Message));
    }

    private sealed class RecordingSource(IConnectionSource inner) : IConnectionSource
    {
        public Name? Environment { get; private set; }

        public string Namespace => inner.Namespace;

        public Task<IReadOnlyList<RawEntry>> ReadProfileAsync(Name profile, Name? environment, CancellationToken cancellationToken)
        {
            Environment = environment;
            return inner.ReadProfileAsync(profile, environment, cancellationToken);
        }
    }

    private sealed class AnyValidator : IEngineValidator
    {
        public Engine Engine => Engine.SqlServer;

        public bool TryValidate(
            string connectionString,
            [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ConnectionTarget? target,
            [System.Diagnostics.CodeAnalysis.NotNullWhen(false)] out string? reason)
        {
            target = new ConnectionTarget("example-host", "", "");
            reason = null;
            return true;
        }
    }
}
