using System.Runtime.Versioning;
using System.Text;
using DbRouter.Core.Names;
using DbRouter.Core.Stores;
using DbRouter.Stores.WindowsCredentialManager.Interop;

namespace DbRouter.Stores.WindowsCredentialManager.Tests;

/// <summary>
/// Uses the real Credential Manager under a test namespace and a profile unique to each test, and
/// deletes only what it created.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsCredentialStoreTests : IAsyncLifetime
{
    private const string TestNamespace = "DBRouterTest";

    private readonly WindowsCredentialStore _store = new(TestNamespace);
    private readonly Name _profile = Name.Create("t" + Guid.NewGuid().ToString("N"));
    private readonly Name _connection = Name.Create("clientA_dev");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Needs Windows Credential Manager.");
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        if (OperatingSystem.IsWindows())
        {
            foreach (var entry in await _store.ReadProfileAsync(_profile, null, CancellationToken.None))
            {
                await _store.DeleteAsync(entry.Target, CancellationToken.None);
            }
        }
    }

    private Task WriteAsync(string content, Name? connection = null) =>
        _store.WriteAsync(_profile, connection ?? _connection, Encoding.UTF8.GetBytes(content), Token);

    private async Task<string[]> ReadAsync() =>
        [.. (await _store.ReadProfileAsync(_profile, null, Token)).Select(e => $"{e.Target}={Encoding.UTF8.GetString(e.Content.Span)}")];

    /// <summary>For changes made straight to Windows, which nobody waited for.</summary>
    private async Task<string[]> ReadWhenVisibleAsync()
    {
        for (var look = 0; look < 20 && (await ReadAsync()).Length == 0; look++)
        {
            await Task.Delay(50, Token);
        }

        return await ReadAsync();
    }

    [Fact]
    public async Task Writes_reads_overwrites_and_deletes()
    {
        Assert.Empty(await ReadAsync());

        await WriteAsync("one á");
        Assert.Equal([$"DBRouterTest:{_profile}:clientA_dev=one á"], await ReadAsync());

        await WriteAsync("two");
        Assert.Equal([$"DBRouterTest:{_profile}:clientA_dev=two"], await ReadAsync());

        var target = $"DBRouterTest:{_profile}:clientA_dev";
        Assert.True(await _store.DeleteAsync(target, Token));
        Assert.False(await _store.DeleteAsync(target, Token));
        Assert.Empty(await ReadAsync());
    }

    [Fact]
    public async Task Finds_profiles_and_connections_ignoring_case()
    {
        await WriteAsync("one");
        await WriteAsync("two", Name.Create("CLIENTA_DEV"));

        var upper = Name.Create(_profile.Value.ToUpperInvariant());
        var entry = Assert.Single(await _store.ReadProfileAsync(upper, null, Token));
        Assert.Equal("two", Encoding.UTF8.GetString(entry.Content.Span));
        Assert.Equal($"DBRouterTest:{_profile}:clientA_dev", entry.Target);

        DeleteDirectly(entry.Target);
        Assert.False(Exists(entry.Target)); // the second write did not create a hidden twin
    }

    [Fact]
    public async Task Deleting_removes_entries_that_differ_only_in_casing()
    {
        // Only another program could leave this behind; Windows shows just one of the two.
        string[] targets = [$"DBRouterTest:{_profile}:clientA_dev", $"DBRouterTest:{_profile}:CLIENTA_DEV"];
        Assert.All(targets, WriteDirectly);
        Assert.Single(await ReadWhenVisibleAsync());
        DeleteDirectly(targets[0]);
        Assert.Single(await ReadWhenVisibleAsync()); // so there were two
        WriteDirectly(targets[0]);

        Assert.True(await _store.DeleteAsync(targets[0], Token));
        Assert.Empty(await ReadAsync());
        Assert.False(Exists(targets[0]));
    }

    [Fact]
    public async Task Deleting_a_name_with_a_wildcard_removes_only_that_entry()
    {
        var odd = $"DBRouterTest:{_profile}:a*b c";
        WriteDirectly(odd);
        await WriteAsync("kept", Name.Create("aXb"));

        Assert.True(await _store.DeleteAsync(odd, Token));
        Assert.Equal([$"DBRouterTest:{_profile}:aXb=kept"], await ReadAsync());
    }

    [Fact]
    public async Task Parallel_changes_are_not_lost()
    {
        await Task.WhenAll(Enumerable.Range(0, 4).Select(writer => Task.Run(
            async () =>
            {
                for (var i = 0; i < 12; i++)
                {
                    var name = Name.Create($"w{writer}_{i % 4}");
                    await WriteAsync($"{i}", name);
                    Assert.Contains($"DBRouterTest:{_profile}:{name}={i}", await ReadAsync());
                    Assert.True(await _store.DeleteAsync($"DBRouterTest:{_profile}:{name}", Token));
                }
            },
            Token)));
        Assert.Empty(await ReadAsync());
    }

    [Fact]
    public async Task Enumerates_the_whole_namespace_and_nothing_else()
    {
        await WriteAsync("one");
        var entries = await _store.EnumerateAllAsync(Token);

        Assert.Contains(entries, e => e.Target == $"DBRouterTest:{_profile}:clientA_dev");
        Assert.All(entries, e => Assert.StartsWith("DBRouterTest:", e.Target, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Never_touches_another_namespace()
    {
        var other = new WindowsCredentialStore("DBRouterTestOther");
        await other.WriteAsync(_profile, _connection, "kept"u8.ToArray(), Token);
        var target = $"DBRouterTestOther:{_profile}:clientA_dev";
        try
        {
            Assert.Empty(await ReadAsync());
            await Assert.ThrowsAsync<ArgumentException>(() => _store.DeleteAsync(target, Token));
            Assert.Single(await other.ReadProfileAsync(_profile, null, Token));
        }
        finally
        {
            await other.DeleteAsync(target, CancellationToken.None);
        }
    }

    [Fact]
    public async Task Stores_a_local_generic_credential_with_comment_and_user_name()
    {
        await WriteAsync("one");
        AssertAttributes($"DBRouterTest:{_profile}:clientA_dev");
    }

    [Fact]
    public async Task Accepts_up_to_the_size_limit_only()
    {
        await WriteAsync(new string('x', _store.MaxContentBytes));
        Assert.Single(await ReadAsync());
        await Assert.ThrowsAsync<StoreException>(() => WriteAsync(new string('x', _store.MaxContentBytes + 1)));
    }

    private static unsafe bool Exists(string target)
    {
        if (!CredentialApi.Read(target, CredentialApi.TypeGeneric, 0, out var credential))
        {
            return false;
        }

        CredentialApi.Free(credential);
        return true;
    }

    // A direct change can take some milliseconds to be seen, and reading cannot tell apart two names
    // that differ only in casing, so there is nothing to poll.
    private static readonly TimeSpan VisibleAfter = TimeSpan.FromMilliseconds(250);

    // Straight to Windows, as another program would, but in turn with the tests running in parallel.
    private static void DeleteDirectly(string target)
    {
        using var turn = new WindowsCredentialStore.ChangeTurn();
        Assert.True(CredentialApi.Delete(target, CredentialApi.TypeGeneric, 0));
        Thread.Sleep(VisibleAfter);
    }

    private static unsafe void WriteDirectly(string target)
    {
        using var turn = new WindowsCredentialStore.ChangeTurn();
        fixed (char* pointer = target)
        {
            var credential = new CredentialApi.Credential
            {
                Type = CredentialApi.TypeGeneric,
                TargetName = pointer,
                Persist = CredentialApi.PersistLocalMachine,
            };
            Assert.True(CredentialApi.Write(in credential, 0));
        }

        Thread.Sleep(VisibleAfter);
    }

    private static unsafe void AssertAttributes(string target)
    {
        Assert.True(CredentialApi.Read(target, CredentialApi.TypeGeneric, 0, out var credential));
        try
        {
            Assert.Equal(CredentialApi.PersistLocalMachine, credential->Persist);
            Assert.Equal("Managed by DB Router MCP", new string(credential->Comment));
            Assert.Equal("clientA_dev", new string(credential->UserName));
        }
        finally
        {
            CredentialApi.Free(credential);
        }
    }
}
