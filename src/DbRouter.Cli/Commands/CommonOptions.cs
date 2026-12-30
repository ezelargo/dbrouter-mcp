using System.CommandLine;
using DbRouter.Core.Names;

namespace DbRouter.Cli.Commands;

/// <summary>Options and arguments shared by several commands.</summary>
internal static class CommonOptions
{
    public static Argument<Name> ConnectionName() => new("name")
    {
        Description = "Connection name.",
        CustomParser = result => ParseName(result.Tokens[0].Value, result.AddError, "connection name"),
    };

    public static Argument<Name> ProfileArgument() => new("profile")
    {
        Description = "Profile name.",
        CustomParser = result => ParseName(result.Tokens[0].Value, result.AddError, "profile name"),
    };

    public static Option<Name> Profile() => Name("--profile", "Profile that groups the connections.", required: true);

    public static Option<Name> Environment() => Name("--env", "Environment, for example dev, test or prod.", required: true);

    public static Option<Name> EnvironmentFilter() =>
        Name("--env", "Only the connections of this environment.", required: false);

    public static Option<Name> Tenant(string description) => Name("--tenant", description, required: false);

    public static Option<bool> Yes() => new("--yes") { Description = "Confirm in advance.", Arity = ArgumentArity.Zero };

    /// <summary>For the commands that only work on the Windows store: explains why AWS is refused.</summary>
    public static Option<string> WindowsStoreOnly() => new("--store")
    {
        Description = $"Where the connections are stored: {StoreOptions.Windows}.",
        CustomParser = result =>
        {
            var store = StoreOptions.Parse(result);
            if (store == StoreOptions.Aws)
            {
                result.AddError(StoreOptions.AwsIsReadOnly);
            }

            return store;
        },
    };

    private static Option<Name> Name(string option, string description, bool required) => new(option)
    {
        Description = description,
        Required = required,
        CustomParser = result => ParseName(result.Tokens[0].Value, result.AddError, $"value for {option}"),
    };

    // The rejected text is not quoted: it could be a secret typed in the wrong place.
    private static Name? ParseName(string text, Action<string> addError, string what)
    {
        if (!Core.Names.Name.TryCreate(text, out var name))
        {
            addError($"Not a valid {what}. {Core.Names.Name.Rules}");
        }

        return name;
    }
}
