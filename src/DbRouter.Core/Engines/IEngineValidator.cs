using System.Diagnostics.CodeAnalysis;
using DbRouter.Core.Connections;

namespace DbRouter.Core.Engines;

/// <summary>Checks connection strings of one engine without opening a connection.</summary>
public interface IEngineValidator
{
    Engine Engine { get; }

    /// <summary>On failure, <paramref name="reason"/> is a fixed text that never quotes the input.</summary>
    bool TryValidate(
        string connectionString,
        [NotNullWhen(true)] out ConnectionTarget? target,
        [NotNullWhen(false)] out string? reason);
}

/// <summary>Non-secret parts of a connection string.</summary>
/// <param name="Server">Shown with the details option.</param>
/// <param name="Database">Shown with the details option; empty when not set.</param>
/// <param name="UserName">Shown only by the migration scan; empty when not set.</param>
public sealed record ConnectionTarget(string Server, string Database, string UserName);
