using DbRouter.Core.Names;

namespace DbRouter.Core.Connections;

/// <summary>
/// The name of a stored entry, <c>&lt;namespace&gt;:&lt;profile&gt;:&lt;connection&gt;</c>. Parsing keeps
/// what could not be understood, so damaged entries can still be listed and removed.
/// </summary>
public sealed class TargetName
{
    /// <summary>Namespace of every real entry. Tests use another one.</summary>
    public const string DefaultNamespace = "DBRouter";

    private TargetName(string text, Name? profile, string connectionText)
    {
        Text = text;
        Profile = profile;
        ConnectionText = connectionText;
        Connection = Name.TryCreate(connectionText, out var name) ? name : null;
    }

    public string Text { get; }

    /// <summary>Null when the profile part is not a valid name: the entry is malformed.</summary>
    public Name? Profile { get; }

    /// <summary>Null when the connection part is not a valid name.</summary>
    public Name? Connection { get; }

    /// <summary>The connection part exactly as stored, valid or not.</summary>
    public string ConnectionText { get; }

    public static string Prefix(string @namespace) => $"{@namespace}:";

    public static string Prefix(string @namespace, Name profile) => $"{@namespace}:{profile}:";

    public static string Format(string @namespace, Name profile, Name connection) =>
        $"{@namespace}:{profile}:{connection}";

    public static bool IsInNamespace(string @namespace, string target) =>
        target.StartsWith(Prefix(@namespace), StringComparison.OrdinalIgnoreCase);

    public static TargetName Parse(string @namespace, string target)
    {
        if (!IsInNamespace(@namespace, target))
        {
            throw new ArgumentException("The target is outside the namespace.", nameof(target));
        }

        var rest = target[Prefix(@namespace).Length..];
        var separator = rest.IndexOf(':', StringComparison.Ordinal);
        return separator >= 0 && Name.TryCreate(rest[..separator], out var profile)
            ? new TargetName(target, profile, rest[(separator + 1)..])
            : new TargetName(target, null, rest);
    }
}
