using System.Globalization;
using DbRouter.Cli;
using DbRouter.Cli.Console;
using DbRouter.Core.Connections;
using DbRouter.Providers.SqlServer;
using DbRouter.Stores.WindowsCredentialManager;

// Every message is in English, whatever the language of the operating system.
CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

#pragma warning disable CA1416 // The store checks the platform on each call, and so does each command.
var store = new WindowsCredentialStore(TargetName.DefaultNamespace);
#pragma warning restore CA1416

return await CliApp.RunAsync(
    new CliServices
    {
        Console = new SystemConsole(),
        Store = store,
        Validators = [new SqlServerConnectionStringValidator()],
        IsWindows = OperatingSystem.IsWindows(),
    },
    args);
