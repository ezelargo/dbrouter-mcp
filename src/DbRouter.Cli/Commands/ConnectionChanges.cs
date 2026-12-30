using System.Diagnostics.CodeAnalysis;
using DbRouter.Core.Connections;
using DbRouter.Core.Names;

namespace DbRouter.Cli.Commands;

/// <summary>What the commands and the confirmation window share to add and remove connections.</summary>
internal static class ConnectionChanges
{
    /// <summary>
    /// Where a connection is or would be stored. An existing profile or connection keeps the casing
    /// it was created with.
    /// </summary>
    /// <param name="Entries">Every entry of the profile.</param>
    public sealed record Place(
        Name Profile, Name Name, StoredConnection? Existing, IReadOnlyList<StoredConnection> Entries)
    {
        /// <summary>The stored values, without the secret ones; null when it does not exist.</summary>
        public string? Current =>
            Existing is null ? null : Existing.Definition?.ToString() ?? $"invalid: {Existing.InvalidReason}";
    }

    public static async Task<Place> FindAsync(
        CliServices services, Name profile, Name name, CancellationToken cancellationToken)
    {
        var entries = await StoreAccess.ReadProfileAsync(services, profile, cancellationToken);
        var existing = entries.FirstOrDefault(e => name.Equals(e.Name));
        return new Place(
            entries.Count > 0 ? entries[0].Target.Profile! : profile, existing?.Name ?? name, existing, entries);
    }

    /// <param name="reason">Why it cannot be stored. Never holds any part of the connection string.</param>
    public static bool TrySerialize(
        CliServices services,
        ConnectionDefinition definition,
        out ReadOnlyMemory<byte> content,
        [NotNullWhen(false)] out string? reason)
    {
        content = default;
        var validator = services.Validators.First(v => v.Engine == definition.Engine);
        if (!validator.TryValidate(definition.ConnectionString, out _, out reason))
        {
            return false;
        }

        if (!DefinitionSerializer.TrySerialize(definition, services.Store.MaxContentBytes, out var bytes))
        {
            reason = "The connection string is too long to be stored.";
            return false;
        }

        content = bytes;
        return true;
    }
}
