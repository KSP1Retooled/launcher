using System.Text.Json.Serialization;

namespace KSP.Retooled.Patch.Models.Manifest;

public enum BundleCompression
{
    [JsonStringEnumMemberName("Lz4")]
    LZ4,

    [JsonStringEnumMemberName("Lz4Hc")]
    LZ4_HC,

    [JsonStringEnumMemberName("Lzma")]
    LZMA
}

/// <summary>
/// The settings that an apply needs to rebuild a compressed UnityFS bundle that
/// the build ships, from the outputs at <c>[path-to-bundle]/[path-in-bundle]</c>.
/// </summary>
public sealed class BundleLayout
{
    /// <summary>
    /// The version of the UnityFS format, from 6 to 8.
    /// </summary>
    public uint Version { get; set; }

    /// <summary>
    /// Always <c>5.x.x</c> in bundles that Unity 5 or later made.
    /// </summary>
    public string GenerationVersion { get; set; } = string.Empty;

    /// <summary>
    /// The version of Unity that built the bundle, for example
    /// <c>2019.4.18f1</c>.
    /// </summary>
    public string EngineVersion { get; set; } = string.Empty;

    /// <summary>
    /// The flags in the bundle's header, apart from the ones that describe how
    /// and where its block and directory info is stored.
    /// </summary>
    public uint Flags { get; set; }

    public BundleCompression Compression { get; set; }

    /// <summary>
    /// The files inside the bundle, in the order that the bundle's directory
    /// lists them.
    /// </summary>
    public List<BundleEntry> Entries { get; set; } = [];
}

public sealed class BundleEntry
{
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// The flags that Unity stores for this entry. The flag 0x04 marks a
    /// serialized file, which is an assets file.
    /// </summary>
    public uint Flags { get; set; }
}
