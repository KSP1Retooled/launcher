using KSP.Retooled.Patch.Models.Manifest;

namespace KSP.Retooled.Patch.UnityFS;

/// <summary>
/// The UnityFS header and the file offsets of the block info and bundle data.
/// </summary>
internal sealed record BundleHeader(
    uint Version, string GenerationVersion, string EngineVersion, BundleFlags Flags,
    uint CompressedInfoSize, int InfoSize, long InfoOffset, long DataOffset)
{
    public static ReadOnlySpan<byte> Signature => "UnityFS\0"u8;

    private const BundleFlags SUPPORTED_FLAGS = BundleFlags.COMPRESSION_MASK
                                              | BundleFlags.BLOCKS_AND_DIRECTORY_COMBINED
                                              | BundleFlags.BLOCKS_INFO_AT_END
                                              | BundleFlags.BLOCK_INFO_NEEDS_PADDING_AT_START;

    public BundleCompression InfoCompression => (BundleCompression)(this.Flags & BundleFlags.COMPRESSION_MASK);

    public static BundleHeader Read(Stream file)
    {
        Span<byte> bytes = stackalloc byte[(int)Math.Min(file.Length, 1024)];
        file.ReadExactly(bytes);
        BigEndianReader reader = new(bytes);
        if (!reader.Bytes(Signature.Length).SequenceEqual(Signature))
        {
            throw new InvalidDataException("invalid UnityFS signature");
        }

        uint version = reader.UInt32();
        if (version is < 6 or > 9)
        {
            throw new InvalidDataException($"UnityFS version {version} is not supported");
        }

        string generation = reader.String();
        string engine = reader.String();
        reader.Int64(); // Declared bundle size. Use the actual file length for bounds checks.
        uint compressedInfoSize = reader.UInt32();
        uint infoSize = reader.UInt32();
        BundleFlags flags = (BundleFlags)reader.UInt32();
        if ((flags & ~SUPPORTED_FLAGS) != 0 || !flags.HasFlag(BundleFlags.BLOCKS_AND_DIRECTORY_COMBINED))
        {
            throw new InvalidDataException($"UnityFS flags 0x{(uint)flags:x} are not supported");
        }

        long headerEnd = version >= 7 ? Align16(reader.Position) : reader.Position;
        bool atEnd = flags.HasFlag(BundleFlags.BLOCKS_INFO_AT_END);
        long infoOffset = atEnd ? file.Length - compressedInfoSize : headerEnd;
        long dataOffset = atEnd ? headerEnd : headerEnd + compressedInfoSize;
        if (flags.HasFlag(BundleFlags.BLOCK_INFO_NEEDS_PADDING_AT_START))
        {
            dataOffset = Align16(dataOffset);
        }

        if (infoOffset < 0 || infoOffset > file.Length - compressedInfoSize || infoSize > 1 << 30)
        {
            throw new InvalidDataException("block and directory info lies outside the file");
        }

        return new BundleHeader(version, generation, engine, flags, compressedInfoSize, (int)infoSize,
                                infoOffset, dataOffset);
    }

    private static long Align16(long position) => (position + 15) & ~15L;
}
