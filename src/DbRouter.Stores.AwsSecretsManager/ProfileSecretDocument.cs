using System.Buffers;
using System.Text.Json;
using DbRouter.Core.Connections;
using DbRouter.Core.Names;
using DbRouter.Core.Stores;

namespace DbRouter.Stores.AwsSecretsManager;

/// <summary>
/// The JSON of one secret, which holds the connections of a profile and environment. Each one is
/// turned into the entry the Windows store would hold, so that the same checks apply to both.
/// </summary>
internal static class ProfileSecretDocument
{
    private static readonly string[] Copied = ["engine", "tenant", "readOnly", "connectionString"];

    /// <param name="problem">Why no connection can be read. Never quotes the content.</param>
    public static IReadOnlyList<RawEntry> Read(Name profile, Name environment, string? json, out string? problem)
    {
        problem = DefinitionSerializer.NotADefinition;
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            // Duplicate properties are refused so that "readOnly" can never have two meanings.
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("formatVersion", out var version)
                || version.ValueKind != JsonValueKind.Number
                || !version.TryGetInt32(out var number))
            {
                return [];
            }

            if (number > ConnectionDefinition.CurrentFormatVersion)
            {
                problem = DefinitionSerializer.NewerVersion;
                return [];
            }

            if (number != ConnectionDefinition.CurrentFormatVersion
                || !document.RootElement.TryGetProperty("connections", out var connections)
                || connections.ValueKind != JsonValueKind.Object)
            {
                return [];
            }

            problem = null;
            return
            [
                .. connections.EnumerateObject().Select(c => new RawEntry(
                    $"{TargetName.Prefix(TargetName.DefaultNamespace, profile)}{c.Name}", Entry(c.Value, environment))),
            ];
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            return [];
        }
    }

    private static ReadOnlyMemory<byte> Entry(JsonElement connection, Name environment)
    {
        if (connection.ValueKind != JsonValueKind.Object)
        {
            // Not a definition, which the reader will say.
            return ReadOnlyMemory<byte>.Empty;
        }

        var content = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(content))
        {
            writer.WriteStartObject();
            writer.WriteNumber("formatVersion", ConnectionDefinition.CurrentFormatVersion);
            writer.WriteString("environment", environment.Value);
            foreach (var name in Copied)
            {
                if (connection.TryGetProperty(name, out var value))
                {
                    writer.WritePropertyName(name);
                    value.WriteTo(writer);
                }
            }

            writer.WriteEndObject();
        }

        return content.WrittenMemory;
    }
}
