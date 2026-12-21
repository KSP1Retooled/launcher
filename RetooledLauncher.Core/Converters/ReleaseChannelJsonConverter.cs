using System.Text.Json;
using System.Text.Json.Serialization;
using KSP.Retooled.Launcher.Releases;

namespace KSP.Retooled.Launcher.Converters;

public sealed class ReleaseChannelJsonConverter  : JsonConverter<ReleaseChannel?>
{
    /// <inheritdoc />
    public override ReleaseChannel? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType is JsonTokenType.Null) return null;
        if (reader.TokenType is not JsonTokenType.String) throw new JsonException("String expected");

        string? value = reader.GetString();
        if (string.IsNullOrEmpty(value)) return ReleaseChannel.Empty;

        return ReleaseChannel.TryParse(value, out ReleaseChannel? channel)
                   ? channel
                   : ReleaseChannel.Empty;
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, ReleaseChannel? value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteStringValue(value.ToString());
        }
    }
}
