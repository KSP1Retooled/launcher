namespace KSP.Retooled.Patch.UnityFS;

/// <summary>
/// The flags in the header of a UnityFS file.
/// </summary>
[Flags]
internal enum ArchiveFlags : uint
{
    /// <summary>
    /// The <see cref="CompressionType"/> of the block and directory info.
    /// </summary>
    COMPRESSION_MASK = 0x3F,

    /// <summary>
    /// The block info and the directory are stored together. Every bundle that
    /// this namespace reads or writes has this flag.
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
