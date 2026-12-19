using System.Text.Json;
using System.Text.Json.Serialization;

namespace KSP.Retooled.Launcher.Utils;

public sealed class ReleaseChannelJsonConverter  : JsonConverter<ReleaseChannel>
{
    /// <inheritdoc />
    public override ReleaseChannel Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType is not JsonTokenType.String) throw new JsonException("String expected");

        string? value = reader.GetString();
        if (string.IsNullOrEmpty(value)) throw new JsonException("Non empty string expected");

        return ReleaseChannel.TryParse(value, out ReleaseChannel channel)
                   ? channel
                   : throw new JsonException($"Could not parse release channel {value} properly");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, ReleaseChannel value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.ToString());
    }
}
