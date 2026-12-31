using System.CommandLine;
using System.Globalization;
using DbRouter.Cli.Mcp;
using DbRouter.Core.Queries;

namespace DbRouter.Cli.Commands;

/// <summary><c>dbrouter serve</c>.</summary>
internal static class ServeCommand
{
    public static Command Build(CliServices services)
    {
        var store = new StoreOptions(required: true, withRefresh: true);
        var profile = CommonOptions.Profile();
        var environment = CommonOptions.EnvironmentFilter();
        var readOnly = Switch("--read-only", "Make every connection read-only, whatever its own setting.");
        var manage = Switch(
            "--manage", "Let the agent propose changes to the stored connections. Each one is confirmed in a window.");
        var confirmTimeout = Number(
            "--confirm-timeout", "Seconds a confirmation window waits.", ServerSettings.ConfirmTimeoutLimit);
        var maxRows = Number("--max-rows", "Rows returned per result set.", QueryOptions.MaxRowsLimit);
        var timeout = Number("--timeout", "Seconds allowed per tool call.", QueryOptions.TimeoutLimit);
        var maxCellChars = Number("--max-cell-chars", "Characters shown per value.", QueryOptions.MaxCellCharsLimit);
        var maxBinaryBytes = Number("--max-binary-bytes", "Bytes shown per binary value.", QueryOptions.MaxBinaryBytesLimit);
        var maxConcurrency = Number("--max-concurrency", "Tool calls running at the same time.", QueryOptions.MaxConcurrencyLimit);
        var logSql = Switch("--log-sql", "Write the SQL text to the log. It can hold private data.");

        var showSql = new Option<ShowSql>("--show-sql")
        {
            Description = "How much of the query the terminal shows while it runs: none, short (its beginning) or full.",
            DefaultValueFactory = _ => ShowSql.None,
            CustomParser = result =>
            {
                switch (result.Tokens[0].Value.ToLowerInvariant())
                {
                    case "none": return ShowSql.None;
                    case "short": return ShowSql.Short;
                    case "full": return ShowSql.Full;
                    default:
                        result.AddError("--show-sql must be none, short or full.");
                        return ShowSql.None;
                }
            },
        };
        var showSqlChars = Number("--show-sql-chars", "Characters shown with --show-sql short.", CallNotice.CharsLimit);

        var command = new Command("serve", "Run the MCP server for one profile. The agent starts it; it is not for typing.")
        {
            store.Store, profile, environment, readOnly, manage, confirmTimeout,
            maxRows, timeout, maxCellChars, maxBinaryBytes, maxConcurrency, logSql, showSql, showSqlChars,
        };
        command.Validators.Add(result =>
        {
            if (result.GetValue(manage) && result.GetValue(readOnly))
            {
                result.AddError("--manage cannot be used with --read-only. Manage connections from another instance.");
            }

            if (result.GetValue(manage) && store.IsAws(result))
            {
                result.AddError($"--manage cannot be used with --store aws. {StoreOptions.AwsIsReadOnly}");
            }
        });
        store.AddAwsOptionsTo(command);
        command.SetAction(async (result, cancellationToken) =>
        {
            var aws = store.ReadAws(result);
            if (aws is null && !StoreAccess.IsAvailable(services))
            {
                return ExitCodes.Failed;
            }

            var settings = new ServerSettings
            {
                Aws = aws,
                Profile = result.GetRequiredValue(profile),
                Environment = result.GetValue(environment),
                ReadOnly = result.GetValue(readOnly),
                Manage = result.GetValue(manage),
                ConfirmTimeoutSeconds = result.GetValue(confirmTimeout),
                Notice = new CallNotice
                {
                    Sql = result.GetValue(showSql),
                    Chars = result.GetValue(showSqlChars),
                },
                Query = new QueryOptions
                {
                    MaxRows = result.GetValue(maxRows),
                    TimeoutSeconds = result.GetValue(timeout),
                    MaxCellChars = result.GetValue(maxCellChars),
                    MaxBinaryBytes = result.GetValue(maxBinaryBytes),
                    MaxConcurrency = result.GetValue(maxConcurrency),
                    LogSql = result.GetValue(logSql),
                },
            };
            return await services.Serve(services, settings, cancellationToken);
        });
        return command;
    }

    private static Option<bool> Switch(string name, string description) =>
        new(name) { Description = description, Arity = ArgumentArity.Zero };

    internal static Option<int> Number(string name, string description, Limit limit) => new(name)
    {
        Description = description,
        DefaultValueFactory = _ => limit.Default,
        CustomParser = result =>
        {
            if (int.TryParse(result.Tokens[0].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                && limit.Accepts(value))
            {
                return value;
            }

            result.AddError(string.Create(
                CultureInfo.InvariantCulture, $"{name} must be a whole number from {limit.Min} to {limit.Max}."));
            return limit.Default;
        },
    };
}
