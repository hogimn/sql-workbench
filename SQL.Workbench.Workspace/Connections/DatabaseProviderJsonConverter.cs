using System.Text.Json;
using System.Text.Json.Serialization;

namespace SqlWorkbench.Workspace;

internal sealed class DatabaseProviderJsonConverter : JsonConverter<string>
{
    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String && reader.GetString() is { } name)
        {
            return name;
        }
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out int legacy))
        {
            return legacy switch
            {
                0 => "Oracle",
                1 => "SQL Server",
                _ => throw new JsonException("Unknown legacy database provider.")
            };
        }
        throw new JsonException("Expected a database provider name.");
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);
}
