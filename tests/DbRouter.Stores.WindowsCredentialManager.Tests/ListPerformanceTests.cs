using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using DbRouter.Cli;
using DbRouter.Core.Names;
using DbRouter.Providers.SqlServer;
using DbRouter.TestSupport;

namespace DbRouter.Stores.WindowsCredentialManager.Tests;

[SupportedOSPlatform("windows")]
public class ListPerformanceTests
{
    [Fact]
    public async Task Lists_100_connections_in_under_2_seconds()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Needs Windows Credential Manager.");
        var token = TestContext.Current.CancellationToken;
        var store = new WindowsCredentialStore("DBRouterTestSpeed");
        var profile = Name.Create("t" + Guid.NewGuid().ToString("N"));
        var content = Encoding.UTF8.GetBytes(
            """{"formatVersion":1,"engine":"sqlserver","environment":"dev","connectionString":"Server=example-host"}""");
        try
        {
            for (var i = 0; i < 100; i++)
            {
                await store.WriteAsync(profile, Name.Create($"c{i}"), content, token);
            }

            var console = new FakeConsole();
            var services = new CliServices
            {
                Console = console,
                Store = store,
                Validators = [new SqlServerConnectionStringValidator()],
                IsWindows = true,
            };
            foreach (var args in (string[][])[["connections", "list", "--profile", profile.Value], ["profiles", "list"]])
            {
                var watch = Stopwatch.StartNew();
                Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(services, args, token));
                Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(2));
            }

            Assert.Equal(100, console.OutText.Split('\n').Count(line => line.EndsWith(" ok", StringComparison.Ordinal)));
        }
        finally
        {
            foreach (var entry in await store.ReadProfileAsync(profile, null, CancellationToken.None))
            {
                await store.DeleteAsync(entry.Target, CancellationToken.None);
            }
        }
    }
}
