using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using DbRouter.Core.Names;

namespace DbRouter.Core.Connections;

/// <summary>Reads and writes the versioned JSON stored for each connection.</summary>
public static class DefinitionSerializer
{
    public const string NotADefinition = "not a valid definition";
    public const string NewerVersion = "written by a newer version";

    /// <summary>False when the result would not fit in <paramref name="maxBytes"/>.</summary>
    public static bool TrySerialize(
        ConnectionDefinition definition, int maxBytes, [NotNullWhen(true)] out byte[]? content)
    {
        var document = new DefinitionDocument
        {
            FormatVersion = ConnectionDefinition.CurrentFormatVersion,
            Engine = definition.Engine.Id,
            Tenant = definition.Tenant?.Value,
            Environment = definition.Environment.Value,
            ReadOnly = definition.ReadOnly,
            ConnectionString = definition.ConnectionString,
        };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(document, DefinitionJsonContext.Default.DefinitionDocument);
        content = bytes.Length <= maxBytes ? bytes : null;
        return content is not null;
    }

    /// <summary>On failure, <paramref name="reason"/> is a fixed text that never quotes the content.</summary>
    public static bool TryDeserialize(
        ReadOnlySpan<byte> content,
        [NotNullWhen(true)] out ConnectionDefinition? definition,
        [NotNullWhen(false)] out string? reason)
    {
        definition = null;
        reason = NotADefinition;

        DefinitionDocument? document;
        try
        {
            // The version is read on its own first: a newer format may not match this one's shape.
            var version = JsonSerializer.Deserialize(content, DefinitionJsonContext.Default.VersionDocument);
            if (version?.FormatVersion > ConnectionDefinition.CurrentFormatVersion)
            {
                reason = NewerVersion;
                return false;
            }

            document = JsonSerializer.Deserialize(content, DefinitionJsonContext.Default.DefinitionDocument);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            return false;
        }

        if (document?.FormatVersion != ConnectionDefinition.CurrentFormatVersion)
        {
            return false;
        }

        if (!Engine.TryParse(document.Engine, out var engine))
        {
            reason = "unknown engine";
            return false;
        }

        Name? tenant = null;
        if (!Name.TryCreate(document.Environment, out var environment)
            || (document.Tenant is not null && !Name.TryCreate(document.Tenant, out tenant))
            || string.IsNullOrWhiteSpace(document.ConnectionString))
        {
            return false;
        }

        definition = new ConnectionDefinition
        {
            Engine = engine,
            Tenant = tenant,
            Environment = environment,
            ReadOnly = document.ReadOnly ?? true,
            ConnectionString = document.ConnectionString,
        };
        reason = null;
        return true;
    }
}

internal sealed class VersionDocument
{
    public int? FormatVersion { get; init; }
}

internal sealed class DefinitionDocument
{
    public int? FormatVersion { get; init; }

    public string? Engine { get; init; }

    public string? Tenant { get; init; }

    public string? Environment { get; init; }

    public bool? ReadOnly { get; init; }

    public string? ConnectionString { get; init; }
}

// Duplicate properties are refused so that "readOnly" can never have two meanings.
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    AllowDuplicateProperties = false)]
[JsonSerializable(typeof(VersionDocument))]
[JsonSerializable(typeof(DefinitionDocument))]
internal sealed partial class DefinitionJsonContext : JsonSerializerContext;
