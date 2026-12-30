using System.Globalization;
using DbRouter.Cli;
using DbRouter.Cli.Console;
using DbRouter.Core.Connections;
using DbRouter.Providers.SqlServer;
using DbRouter.Stores.WindowsCredentialManager;

// Every message is in English, whatever the language of the operating system.
CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

// Only for the tests that start this program: keeps them away from the real connections.
var storeNamespace = TargetName.DefaultNamespace;
if (Environment.GetEnvironmentVariable("DBROUTER_TEST_NAMESPACE") is { Length: > 0 } testNamespace)
{
    if (!testNamespace.StartsWith("DBRouterTest", StringComparison.Ordinal) || !testNamespace.All(char.IsAsciiLetterOrDigit))
    {
        Console.Error.WriteLine("DBROUTER_TEST_NAMESPACE must start with DBRouterTest.");
        return ExitCodes.InvalidUsage;
    }

    Console.Error.WriteLine($"Warning: using the test namespace {testNamespace}.");
    storeNamespace = testNamespace;
}

#pragma warning disable CA1416 // The store checks the platform on each call, and so does each command.
var store = new WindowsCredentialStore(storeNamespace);
#pragma warning restore CA1416

return await CliApp.RunAsync(
    new CliServices
    {
        Console = new SystemConsole(),
        Store = store,
        Validators = [new SqlServerConnectionStringValidator()],
        Providers = [new SqlServerProvider()],
        IsWindows = OperatingSystem.IsWindows(),
    },
    args);
