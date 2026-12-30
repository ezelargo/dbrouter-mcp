using DbRouter.Cli.Output;
using DbRouter.Core.Connections;
using DbRouter.Core.Names;
using DbRouter.Core.Stores;

namespace DbRouter.Cli.Commands;

/// <summary>Reads checked entries for the commands, and reports what was not found.</summary>
internal static class StoreAccess
{
    /// <summary>False, after saying so, when this system does not have the Windows store.</summary>
    public static bool IsAvailable(CliServices services)
    {
        if (!services.IsWindows)
        {
            services.Console.Error.WriteLine(CliApp.NotWindows);
        }

        return services.IsWindows;
    }

    public static async Task<IReadOnlyList<StoredConnection>> ReadProfileAsync(
        CliServices services, Name profile, CancellationToken cancellationToken) =>
        await ReadProfileAsync(services, services.Store, profile, null, cancellationToken);

    public static async Task<IReadOnlyList<StoredConnection>> ReadProfileAsync(
        CliServices services,
        IConnectionSource source,
        Name profile,
        Name? environment,
        CancellationToken cancellationToken) =>
        Check(
            new EntryReader(source.Namespace, services.Validators),
            await source.ReadProfileAsync(profile, environment, cancellationToken));

    /// <summary>Every entry in the namespace, malformed ones included.</summary>
    public static async Task<IReadOnlyList<StoredConnection>> ReadAllAsync(
        CliServices services, CancellationToken cancellationToken) =>
        Check(services.EntryReader, await services.Store.EnumerateAllAsync(cancellationToken));

    /// <summary>Removes exactly the entries that were shown to the user.</summary>
    public static async Task DeleteAsync(
        CliServices services, IEnumerable<StoredConnection> entries, CancellationToken cancellationToken)
    {
        foreach (var entry in entries)
        {
            await services.Store.DeleteAsync(entry.Target.Text, cancellationToken);
        }
    }

    public static string Count(int count, string one, string? many = null) =>
        count == 1 ? $"1 {one}" : $"{count} {many ?? one + "s"}";

    /// <summary>Connection names on one line, safe to print even when invalid.</summary>
    public static string Names(IEnumerable<StoredConnection> entries) =>
        string.Join(", ", entries.Select(e => TableWriter.Clean(e.Target.ConnectionText)));

    public static async Task ReportUnknownProfileAsync(
        CliServices services, Name profile, CancellationToken cancellationToken)
    {
        var entries = await ReadAllAsync(services, cancellationToken);
        var profiles = entries
            .Select(e => e.Target.Profile)
            .OfType<Name>()
            .Distinct()
            .Select(p => p.Value)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

        services.Console.Error.WriteLine($"Profile '{profile}' does not exist.");
        services.Console.Error.WriteLine(profiles.Count == 0
            ? "There are no profiles yet. Adding a connection creates its profile."
            : $"Existing profiles: {string.Join(", ", profiles)}");
    }

    private static List<StoredConnection> Check(EntryReader reader, IReadOnlyList<RawEntry> entries) =>
        [.. entries.Select(reader.Read).OrderBy(e => e.Target.Text, StringComparer.OrdinalIgnoreCase)];
}
