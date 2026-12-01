using KSP.Retooled.Patch.IO;
using KSP.Retooled.Patch.Models.Manifest;

namespace KSP.Retooled.Patch.UnityFS;

/// <summary>
/// A UnityFS asset bundle: one Unity file that holds several files, usually
/// compressed. This class reads UnityFS versions 6 to 9, and is not
/// thread-safe.
/// </summary>
internal sealed class BundleFile : IDisposable
{
    private static readonly byte[] Signature = [.."UnityFS\0"u8];

    private const ArchiveFlags SUPPORTED_FLAGS = ArchiveFlags.COMPRESSION_MASK
                                               | ArchiveFlags.BLOCKS_AND_DIRECTORY_COMBINED
                                               | ArchiveFlags.BLOCKS_INFO_AT_END
                                               | ArchiveFlags.BLOCK_INFO_NEEDS_PADDING_AT_START;

    private readonly Block[] blocks;
    private readonly Dictionary<string, Entry> entries = new(StringComparer.Ordinal);
    private readonly FileStream file;

    private BundleFile(
        FileStream file, Block[] blocks, List<Entry> directory, BundleLayout? layout)
    {
        this.file = file;
        this.blocks = blocks;
        this.Layout = layout;
        foreach (Entry entry in directory)
        {
            if (!string.IsNullOrEmpty(entry.Name))
                this.entries.TryAdd(entry.Name, entry);
        }
    }

    /// <summary>
    /// The settings that <see cref="BundleWriter"/> needs to rebuild this
    /// bundle, or null if a patch should keep the bundle as an ordinary file:
    /// its data is uncompressed, or the writer can't reproduce it.
    /// </summary>
    public BundleLayout? Layout { get; }

    /// <summary>
    /// The name and uncompressed size of each file inside the bundle.
    /// </summary>
    public IEnumerable<(string Name, long Size)> Entries =>
        this.entries.Values.Select(e => (e.Name, e.Size));

    public void Dispose() => this.file.Dispose();

    public static bool IsBundle(string path)
    {
        Span<byte> magic = stackalloc byte[Signature.Length];
        using FileStream stream = File.OpenRead(path);
        int read = stream.ReadAtLeast(magic, magic.Length, false);
        return read == magic.Length && magic.SequenceEqual(Signature);
    }

    /// <summary>
    /// Opens the bundle at <paramref name="path"/>. Returns null if the file is
    /// not a UnityFS bundle.
    /// </summary>
    /// <exception cref="InvalidDataException">
    /// The file starts with the UnityFS signature, but it can't be read.
    /// </exception>
    public static BundleFile? Open(string path)
    {
        if (!IsBundle(path))
            return null;

        FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        try
        {
            return Read(file);
        }
        catch (InvalidDataException e)
        {
            file.Dispose();
            throw new InvalidDataException($"{path}: unreadable UnityFS bundle: {e.Message}", e);
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Splits an install-relative path into a bundle path and an entry name, if
    /// the path refers to a file inside a bundle. For example,
    /// <c>GameData/Squad/squadcore.ksp/CAB-0123</c> refers to the entry
    /// <c>CAB-0123</c> inside <c>GameData/Squad/squadcore.ksp</c>. Returns null
    /// if the path refers to an ordinary file, or to nothing.
    /// </summary>
    public static (string Bundle, string Entry)? Split(string root, string relative)
    {
        if (File.Exists(Path.Combine(root, relative)))
            return null;

        // An entry name can contain '/' itself, so the bundle is the closest
        // parent path that is a file.
        for (int slash = relative.LastIndexOf('/');
             slash > 0;
             slash = relative.LastIndexOf('/', slash - 1))
        {
            string parent = relative[..slash];
            if (File.Exists(Path.Combine(root, parent)))
                return (parent, relative[(slash + 1)..]);
        }

        return null;
    }

    public bool TryGetSize(string entry, out long size)
    {
        if (this.entries.TryGetValue(entry, out Entry? found))
        {
            size = found.Size;
            return true;
        }

        size = -1;
        return false;
    }

    /// <summary>
    /// Writes the uncompressed bytes of each entry that
    /// <paramref name="outputs"/> names to its stream.
    /// </summary>
    /// <exception cref="InvalidDataException">
    /// The data can't be read.
    /// </exception>
    public void Extract(IReadOnlyDictionary<string, Stream> outputs)
    {
        List<(Entry Entry, Stream Output)> wanted =
        [
            ..outputs.Select(o => (this.entries[o.Key], o.Value)).OrderBy(w => w.Item1.Offset)
        ];

        byte[] buffer = new byte[1 << 20];

        // Blocks are read once each, in order, and only if a wanted entry has
        // bytes in them. An LZMA block can hold the whole bundle, so it's read
        // as a stream rather than into memory.
        foreach (Block block in this.blocks)
        {
            long blockEnd = block.DataOffset + block.Size;
            List<(Entry Entry, Stream Output)> inBlock =
            [
                ..wanted.Where(w => w.Entry.Offset < blockEnd
                                 && w.Entry.Offset + w.Entry.Size > block.DataOffset)
            ];
            if (inBlock.Count is 0)
                continue;

            Stream data = OpenBlock(block);
            try
            {
                long at = 0;
                foreach ((Entry entry, Stream output) in inBlock)
                {
                    long start = Math.Max(entry.Offset, block.DataOffset) - block.DataOffset;
                    long end = Math.Min(entry.Offset + entry.Size, blockEnd) - block.DataOffset;

                    // Entries don't normally overlap, but if they do, the
                    // block has to be read again from its start.
                    if (start < at)
                    {
                        data.Dispose();
                        data = OpenBlock(block);
                        at = 0;
                    }

                    Copy(data, Stream.Null, start - at, buffer);
                    Copy(data, output, end - start, buffer);
                    at = end;
                }
            }
            finally
            {
                data.Dispose();
            }
        }
    }

    private static BundleFile Read(FileStream file)
    {
        // The header holds two strings, Unity's version numbers, so 1 KB is
        // more than enough for it.
        byte[] head = new byte[Math.Min(file.Length, 1024)];
        file.ReadExactly(head);
        BigEndianReader header = new(head);
        header.Bytes(Signature.Length);

        uint version = header.UInt32();
        if (version is < 6 or > 9)
            throw new InvalidDataException($"UnityFS version {version} is not supported");

        string generation = header.String();
        string engine = header.String();
        header.Int64();
        uint infoCompressedSize = header.UInt32();
        uint infoSize = header.UInt32();
        ArchiveFlags flags = (ArchiveFlags)header.UInt32();
        bool combined = flags.HasFlag(ArchiveFlags.BLOCKS_AND_DIRECTORY_COMBINED);
        if ((flags & ~SUPPORTED_FLAGS) != 0 || !combined)
            throw new InvalidDataException($"UnityFS flags 0x{(uint)flags:x} are not supported");

        long position = header.Position;
        if (version >= 7)
            position = Align16(position);

        bool atEnd = flags.HasFlag(ArchiveFlags.BLOCKS_INFO_AT_END);
        long infoOffset = atEnd ? file.Length - infoCompressedSize : position;
        long dataOffset = atEnd ? position : position + infoCompressedSize;
        if (flags.HasFlag(ArchiveFlags.BLOCK_INFO_NEEDS_PADDING_AT_START))
            dataOffset = Align16(dataOffset);

        if (infoOffset < 0 || infoOffset + infoCompressedSize > file.Length || infoSize > 1 << 30)
            throw new InvalidDataException("block and directory info lies outside the file");

        byte[] compressed = new byte[infoCompressedSize];
        file.Position = infoOffset;
        file.ReadExactly(compressed);
        CompressionType infoCompression = (CompressionType)(flags & ArchiveFlags.COMPRESSION_MASK);
        byte[] info = Codec.Decompress(infoCompression, compressed, (int)infoSize);

        BigEndianReader reader = new(info);
        (Block[] blocks, List<Entry> directory) =
            ReadInfo(ref reader, version, dataOffset, file.Length);
        BundleLayout? layout = LayoutOf(version, generation, engine, flags, blocks, directory);
        return new BundleFile(file, blocks, directory, layout);
    }

    private static (Block[], List<Entry>) ReadInfo(
        ref BigEndianReader reader, uint version, long dataOffset, long fileLength)
    {
        // A hash of the data, which Unity leaves as zeros.
        reader.Bytes(16);

        int blockCount = reader.Int32();
        if (blockCount < 0)
            throw new InvalidDataException("negative block count");

        Block[] blocks = new Block[blockCount];
        long uncompressed = 0, next = dataOffset;
        for (int i = 0; i < blockCount; i++)
        {
            uint size = reader.UInt32();
            uint compressedSize = reader.UInt32();
            CompressionType type = (CompressionType)(reader.UInt16() & 0x3F);
            if (type is not (CompressionType.NONE or CompressionType.LZMA
                             or CompressionType.LZ4 or CompressionType.LZ4_HC))
            {
                throw new InvalidDataException($"unsupported block compression {(int)type}");
            }

            // Version 9 gives each block's offset from the start of the data,
            // because it aligns each block to 16 bytes. Earlier versions store
            // the blocks one after another.
            long fileOffset = version >= 9 ? dataOffset + reader.Int64() : next;
            if (fileOffset < dataOffset || fileOffset + compressedSize > fileLength)
                throw new InvalidDataException($"block {i} lies outside the file");

            blocks[i] = new Block(fileOffset, uncompressed, size, compressedSize, type);
            uncompressed += size;
            next = fileOffset + compressedSize;
        }

        int entryCount = reader.Int32();
        if (entryCount < 0)
            throw new InvalidDataException("negative entry count");

        List<Entry> directory = new(entryCount);
        for (int i = 0; i < entryCount; i++)
        {
            long offset = reader.Int64();
            long size = reader.Int64();
            uint flags = reader.UInt32();
            string name = reader.String();
            if (offset < 0 || size < 0 || offset + size > uncompressed)
                throw new InvalidDataException($"entry {name} lies outside the data");

            directory.Add(new Entry(name, offset, size, flags));
        }

        // Anything left over means that the block records weren't the size
        // that this reader expects for the bundle's version.
        if (!reader.AtEnd)
            throw new InvalidDataException("block and directory info has unexpected bytes");

        return (blocks, directory);
    }

    /// <summary>
    /// Reads the settings that are needed to rebuild a bundle. Returns null if
    /// the bundle should stay an ordinary file (see <see cref="Layout"/>).
    /// </summary>
    private static BundleLayout? LayoutOf(
        uint version,
        string generation,
        string engine,
        ArchiveFlags flags,
        Block[] blocks,
        List<Entry> directory)
    {
        // A bundle can store some blocks uncompressed, but all of its
        // compressed blocks use the same compression, so the first one gives
        // it.
        CompressionType type = blocks.Select(b => b.Compression)
                                     .FirstOrDefault(c => c is not CompressionType.NONE);

        BundleCompression? compression = type switch
        {
            CompressionType.LZMA   => BundleCompression.LZMA,
            CompressionType.LZ4    => BundleCompression.LZ4,
            CompressionType.LZ4_HC => BundleCompression.LZ4_HC,
            _                      => null
        };

        if (compression is null)
            return null;

        // The writer compresses LZMA data as one block, which Lzma.Net holds
        // in one array.
        long size = directory.Sum(e => e.Size);
        if (compression is BundleCompression.LZMA && size > Codec.MaxLzmaSize)
            return null;

        // Each entry is rebuilt from an output at <bundle>/<name>, so every
        // name must be unique and not empty.
        HashSet<string> names = new(StringComparer.Ordinal);
        if (!directory.All(e => !string.IsNullOrEmpty(e.Name) && names.Add(e.Name)))
            return null;

        ArchiveFlags kept = ArchiveFlags.BLOCKS_AND_DIRECTORY_COMBINED
                          | ArchiveFlags.BLOCK_INFO_NEEDS_PADDING_AT_START;
        return new BundleLayout
        {
            Version           = version,
            GenerationVersion = generation,
            EngineVersion     = engine,
            Flags             = (uint)(flags & kept),
            Compression       = compression.Value,
            Entries =
            [
                ..directory.Select(e => new BundleEntry
                {
                    Name  = e.Name,
                    Flags = e.Flags
                })
            ]
        };
    }

    /// <summary>
    /// A stream of the bytes that <paramref name="block"/> holds once
    /// decompressed.
    /// </summary>
    private Stream OpenBlock(Block block)
    {
        this.file.Position = block.FileOffset;
        if (block.Compression is CompressionType.NONE)
            return new BoundedStream(this.file, block.Size);

        byte[] compressed = new byte[block.CompressedSize];
        this.file.ReadExactly(compressed);
        if (block.Compression is CompressionType.LZMA)
            return Codec.OpenLzma(compressed, block.Size);

        return new MemoryStream(Codec.Decompress(block.Compression, compressed, (int)block.Size));
    }

    private static void Copy(Stream input, Stream output, long count, byte[] buffer)
    {
        while (count > 0)
        {
            int n = input.Read(buffer, 0, (int)Math.Min(buffer.Length, count));
            if (n is 0)
                throw new InvalidDataException("bundle block is shorter than its block info");

            output.Write(buffer, 0, n);
            count -= n;
        }
    }

    private static long Align16(long position) => (position + 15) & ~15L;

    /// <param name="FileOffset">Where the block starts in the file.</param>
    /// <param name="DataOffset">
    /// Where the block's bytes start in the bundle's data, once decompressed.
    /// </param>
    private sealed record Block(
        long FileOffset,
        long DataOffset,
        uint Size,
        uint CompressedSize,
        CompressionType Compression);

    /// <param name="Offset">
    /// Where the entry starts in the bundle's data.
    /// </param>
    private sealed record Entry(string Name, long Offset, long Size, uint Flags);
}
