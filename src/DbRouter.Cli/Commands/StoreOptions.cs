using System.CommandLine;
using System.CommandLine.Parsing;
using DbRouter.Stores.AwsSecretsManager;

namespace DbRouter.Cli.Commands;

/// <summary><c>--store</c> and the options that only make sense with AWS.</summary>
internal sealed class StoreOptions
{
    public const string Windows = "windows";
    public const string Aws = "aws";
    public const string AwsIsReadOnly =
        "Connections in AWS are managed by your infrastructure team; this tool only reads them.";

    private readonly Option<string> _profile = Text(
        "--aws-profile",
        "AWS profile to sign in with. Without it, the default AWS credentials are used.",
        AwsStoreOptions.IsValidProfile);

    private readonly Option<string> _region = Text(
        "--aws-region", "AWS region of the secrets. Without it, the region of the AWS profile.", AwsStoreOptions.IsValidRegion);

    private readonly Option<string> _prefix = Text(
        "--secret-prefix",
        $"Start of the secret names. The default is {AwsStoreOptions.DefaultPrefix}",
        AwsStoreOptions.IsValidPrefix);

    private readonly Option<int>? _refresh;

    public StoreOptions(bool required, bool withRefresh)
    {
        Store = new Option<string>("--store")
        {
            Description = $"Where the connections are stored: {Windows} or {Aws}.",
            Required = required,
            CustomParser = Parse,
        };
        if (withRefresh)
        {
            _refresh = ServeCommand.Number(
                "--aws-refresh", "Seconds before the secrets are read again; 0 for every call.", AwsStoreOptions.RefreshLimit);
        }
    }

    public Option<string> Store { get; }

    public static string Parse(ArgumentResult result)
    {
        foreach (var store in (string[])[Windows, Aws])
        {
            if (result.Tokens[0].Value.Equals(store, StringComparison.OrdinalIgnoreCase))
            {
                return store;
            }
        }

        result.AddError($"Not a known store. Use {Windows} or {Aws}.");
        return Windows;
    }

    public void AddAwsOptionsTo(Command command)
    {
        Option[] options = _refresh is null ? [_profile, _region, _prefix] : [_profile, _region, _prefix, _refresh];
        foreach (var option in options)
        {
            command.Options.Add(option);
        }

        command.Validators.Add(result =>
        {
            if (IsAws(result))
            {
                return;
            }

            foreach (var option in options.Where(o => result.GetResult(o) is { Implicit: false }))
            {
                result.AddError($"{option.Name} can only be used with --store aws.");
            }
        });
    }

    // From the text: while validating, the value may not have been understood.
    public bool IsAws(CommandResult result) =>
        result.GetResult(Store)?.Tokens is [var token, ..] && token.Value.Equals(Aws, StringComparison.OrdinalIgnoreCase);

    /// <summary>Null for the Windows store.</summary>
    public AwsStoreOptions? ReadAws(ParseResult result) => result.GetValue(Store) != Aws
        ? null
        : new AwsStoreOptions
        {
            Profile = result.GetValue(_profile),
            Region = result.GetValue(_region),
            SecretPrefix = result.GetValue(_prefix) ?? AwsStoreOptions.DefaultPrefix,
            RefreshSeconds = _refresh is null ? AwsStoreOptions.RefreshLimit.Default : result.GetValue(_refresh),
        };

    private static Option<string> Text(string name, string description, Func<string, bool> isValid) => new(name)
    {
        Description = description,
        CustomParser = result =>
        {
            var value = result.Tokens[0].Value;
            if (!isValid(value))
            {
                // Not quoted: it could be a secret typed in the wrong place.
                result.AddError($"Not a valid value for {name}.");
            }

            return value;
        },
    };
}
