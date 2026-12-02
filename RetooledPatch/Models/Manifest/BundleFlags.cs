namespace KSP.Retooled.Patch.Models.Manifest;

/// <summary>
/// The flags in the header of a UnityFS bundle.
/// </summary>
[Flags]
public enum BundleFlags : uint
{
    NONE = 0,

    /// <summary>
    /// The <see cref="BundleCompression"/> of the block and directory info.
    /// </summary>
    COMPRESSION_MASK = 0x3F,

    /// <summary>
    /// The block info and the directory are stored together. Every bundle that
    /// the UnityFS reader and writer handle has this flag.
    /// </summary>
    BLOCKS_AND_DIRECTORY_COMBINED = 0x40,

    /// <summary>
    /// The block and directory info is at the end of the file instead of after
    /// the header.
    /// </summary>
    BLOCKS_INFO_AT_END = 0x80,

    /// <summary>
    /// The data starts at a multiple of 16 bytes.
    /// </summary>
    BLOCK_INFO_NEEDS_PADDING_AT_START = 0x200
}

/// <summary>
/// The flags that Unity stores for each file in a UnityFS bundle's directory.
/// </summary>
[Flags]
public enum BundleEntryFlags : uint
{
    NONE = 0,

    DIRECTORY = 0x01,

    DELETED = 0x02,

    /// <summary>
    /// The entry is a serialized file, which is an assets file.
    /// </summary>
    SERIALIZED_FILE = 0x04
}
