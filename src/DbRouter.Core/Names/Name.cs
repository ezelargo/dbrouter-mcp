using System.Diagnostics.CodeAnalysis;

namespace DbRouter.Core.Names;

/// <summary>
/// A valid profile, connection, tenant or environment name: 1 to 64 ASCII letters, digits, '_' or
/// '-'. Compared ignoring case; the original casing is kept for display.
/// </summary>
public sealed class Name : IEquatable<Name>
{
    public const int MaxLength = 64;

    /// <summary>Explains the rules. Never includes the rejected text, which could be a secret.</summary>
    public const string Rules = "Names use 1 to 64 letters, digits, '_' or '-'.";

    private Name(string value) => Value = value;

    public string Value { get; }

    public static bool TryCreate(string? text, [NotNullWhen(true)] out Name? name)
    {
        name = text is { Length: > 0 and <= MaxLength } && text.All(IsAllowed) ? new Name(text) : null;
        return name is not null;
    }

    public static Name Create(string? text) =>
        TryCreate(text, out var name) ? name : throw new ArgumentException(Rules, nameof(text));

    public bool Equals(Name? other) =>
        other is not null && string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

    public override bool Equals(object? obj) => Equals(obj as Name);

    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Value);

    public override string ToString() => Value;

    private static bool IsAllowed(char c) => char.IsAsciiLetterOrDigit(c) || c is '_' or '-';
}
