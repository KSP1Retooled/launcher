using System.Text.Json.Serialization;

namespace KSP.Retooled.Launcher.Releases.GitCodeOld;

[JsonSerializable(typeof(List<GitCodeRelease>))]
internal sealed partial class GitCodeOldJsonContext : JsonSerializerContext;
