using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace KSP.Retooled.Launcher.Releases.GitCode.Models;

[JsonSerializable(typeof(ImmutableArray<GitCodeRelease>))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, NumberHandling = JsonNumberHandling.AllowReadingFromString)]
public sealed partial class GitCodeJsonContext : JsonSerializerContext;
