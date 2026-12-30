using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using DbRouter.Core.Names;

namespace DbRouter.Cli.Mcp.Management;

public enum ChangeAction
{
    Add,
    Replace,
    Remove,
}

/// <summary>What the server asks the confirmation window to do. Holds nothing secret.</summary>
public sealed record ChangeRequest
{
    public required ChangeAction Action { get; init; }

    public required Name Profile { get; init; }

    public required Name Connection { get; init; }

    public Name? Tenant { get; init; }

    /// <summary>Always present, except to remove.</summary>
    public Name? Environment { get; init; }

    public bool Writable { get; init; }

    /// <summary>Seconds after which the window closes by itself.</summary>
    public required int DeadlineSeconds { get; init; }

    public string ToJson() => JsonSerializer.Serialize(
        new Wire(Action, Profile.Value, Connection.Value, Tenant?.Value, Environment?.Value, Writable, DeadlineSeconds),
        ChangeJson.Options);

    public static bool TryParse(string? json, [NotNullWhen(true)] out ChangeRequest? request)
    {
        request = null;
        if (!ChangeJson.TryRead<Wire>(json, out var wire)
            || !Name.TryCreate(wire.Profile, out var profile)
            || !Name.TryCreate(wire.Connection, out var connection)
            || !TryOptional(wire.Tenant, out var tenant)
            || !TryOptional(wire.Environment, out var environment)
            || (environment is null && wire.Action != ChangeAction.Remove)
            || !ServerSettings.ConfirmTimeoutLimit.Accepts(wire.DeadlineSeconds))
        {
            return false;
        }

        request = new ChangeRequest
        {
            Action = wire.Action,
            Profile = profile,
            Connection = connection,
            Tenant = tenant,
            Environment = environment,
            Writable = wire.Writable,
            DeadlineSeconds = wire.DeadlineSeconds,
        };
        return true;
    }

    private static bool TryOptional(string? text, out Name? name)
    {
        name = null;
        return text is null || Name.TryCreate(text, out name);
    }

    private sealed record Wire(
        ChangeAction Action,
        string Profile,
        string Connection,
        string? Tenant,
        string? Environment,
        bool Writable,
        int DeadlineSeconds);
}

public enum ChangeResult
{
    Saved,
    Removed,

    /// <summary>The developer said no.</summary>
    Cancelled,

    /// <summary>Nobody answered in time.</summary>
    Expired,

    /// <summary>It could not be done; the detail says why.</summary>
    Refused,

    /// <summary>The window went away without an answer.</summary>
    Closed,

    /// <summary>The developer has not finished; the window goes on without the call.</summary>
    StillOpen,

    /// <summary>Another window is open.</summary>
    Busy,

    /// <summary>The window could not be opened.</summary>
    NoWindow,
}

/// <param name="Detail">The stored values or the reason. Never holds a secret.</param>
public sealed record ChangeOutcome(ChangeResult Result, string? Detail = null)
{
    public string ToJson() => JsonSerializer.Serialize(this, ChangeJson.Options);

    public static ChangeOutcome Parse(string? json) =>
        ChangeJson.TryRead<ChangeOutcome>(json, out var outcome) ? outcome : new ChangeOutcome(ChangeResult.Closed);
}

/// <summary>One JSON object per line.</summary>
internal static class ChangeJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
    };

    public static bool TryRead<T>(string? json, [NotNullWhen(true)] out T? value)
        where T : class
    {
        value = null;
        try
        {
            value = json is null ? null : JsonSerializer.Deserialize<T>(json, Options);
        }
        catch (JsonException)
        {
            // Not one of ours; the caller handles it.
        }

        return value is not null;
    }
}
