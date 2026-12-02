using System.Text.Json.Serialization;

namespace KSP.Retooled.Patch.Models.Manifest;

/// <summary>
/// How a block of a UnityFS bundle, or its block and directory info, is
/// compressed.
/// </summary>
public enum BundleCompression
{
    [JsonStringEnumMemberName("None")]
    NONE = 0,

    [JsonStringEnumMemberName("Lzma")]
    LZMA = 1,

    [JsonStringEnumMemberName("Lz4")]
    LZ4 = 2,

    [JsonStringEnumMemberName("Lz4Hc")]
    LZ4_HC = 3
}
