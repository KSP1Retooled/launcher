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
            {
                this.entries.TryAdd(entry.Name, entry);
            }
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
        Span<byte> magic = stackalloc byte[BundleHeader.Signature.Length];
        using FileStream stream = File.OpenRead(path);
        int read = stream.ReadAtLeast(magic, magic.Length, false);
        return read == magic.Length && magic.SequenceEqual(BundleHeader.Signature);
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
        {
            return null;
        }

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
        {
            return null;
        }

        // An entry name can contain '/' itself, so the bundle is the closest
        // parent path that is a file.
        for (int slash = relative.LastIndexOf('/');
             slash > 0;
             slash = relative.LastIndexOf('/', slash - 1))
        {
            string parent = relative[..slash];
            if (File.Exists(Path.Combine(root, parent)))
            {
                return (parent, relative[(slash + 1)..]);
            }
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
            {
                continue;
            }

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
        BundleHeader header = BundleHeader.Read(file);
        byte[] compressed = new byte[header.CompressedInfoSize];
        file.Position = header.InfoOffset;
        file.ReadExactly(compressed);
        byte[] info = Codec.Decompress(header.InfoCompression, compressed, header.InfoSize);

        BigEndianReader reader = new(info);
        (Block[] blocks, List<Entry> directory) =
            ReadInfo(ref reader, header, file.Length);
        BundleLayout? layout = LayoutOf(header, blocks, directory);
        return new BundleFile(file, blocks, directory, layout);
    }

    private static (Block[], List<Entry>) ReadInfo(
        ref BigEndianReader reader, BundleHeader header, long fileLength)
    {
        // A hash of the data, which Unity leaves as zeros.
        reader.Bytes(16);

        int blockCount = reader.Int32();
        if (blockCount < 0)
        {
            throw new InvalidDataException("negative block count");
        }

        Block[] blocks = new Block[blockCount];
        long uncompressed = 0, next = header.DataOffset;
        for (int i = 0; i < blockCount; i++)
        {
            Block block = Block.Read(ref reader, header, next, uncompressed);
            if (block.FileOffset < header.DataOffset || block.FileOffset > fileLength - block.CompressedSize)
            {
                throw new InvalidDataException($"block {i} lies outside the file");
            }

            blocks[i] = block;
            uncompressed += block.Size;
            next = block.FileOffset + block.CompressedSize;
        }

        int entryCount = reader.Int32();
        if (entryCount < 0)
        {
            throw new InvalidDataException("negative entry count");
        }

        List<Entry> directory = new(entryCount);
        for (int i = 0; i < entryCount; i++)
        {
            directory.Add(Entry.Read(ref reader, uncompressed));
        }

        // Anything left over means that the block records weren't the size
        // that this reader expects for the bundle's version.
        if (!reader.AtEnd)
        {
            throw new InvalidDataException("block and directory info has unexpected bytes");
        }

        return (blocks, directory);
    }

    /// <summary>
    /// Reads the settings that are needed to rebuild a bundle. Returns null if
    /// the bundle should stay an ordinary file (see <see cref="Layout"/>).
    /// </summary>
    private static BundleLayout? LayoutOf(
        BundleHeader header, Block[] blocks, List<Entry> directory)
    {
        // A bundle can store some blocks uncompressed, but all of its
        // compressed blocks use the same compression, so the first one gives
        // it.
        BundleCompression compression = blocks
            .Select(b => b.Compression)
            .FirstOrDefault(c => c is not BundleCompression.NONE);
        if (compression is BundleCompression.NONE)
        {
            return null;
        }

        // The writer compresses LZMA data as one block, which Lzma.Net holds
        // in one array.
        long size = directory.Sum(e => e.Size);
        if (compression is BundleCompression.LZMA && size > Codec.MaxLzmaSize)
        {
            return null;
        }

        // Each entry is rebuilt from an output at <bundle>/<name>, so every
        // name must be unique and not empty.
        HashSet<string> names = new(StringComparer.Ordinal);
        if (!directory.All(e => !string.IsNullOrEmpty(e.Name) && names.Add(e.Name)))
        {
            return null;
        }

        BundleFlags kept = BundleFlags.BLOCKS_AND_DIRECTORY_COMBINED
                         | BundleFlags.BLOCK_INFO_NEEDS_PADDING_AT_START;
        return new BundleLayout
        {
            Version           = header.Version,
            GenerationVersion = header.GenerationVersion,
            EngineVersion     = header.EngineVersion,
            Flags             = header.Flags & kept,
            Compression       = compression,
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
        if (block.Compression is BundleCompression.NONE)
        {
            return new BoundedStream(this.file, block.Size);
        }

        if (block.Compression is BundleCompression.LZMA)
        {
            return Codec.OpenLzma(this.file, block.CompressedSize, block.Size);
        }

        byte[] compressed = new byte[block.CompressedSize];
        this.file.ReadExactly(compressed);

        return new MemoryStream(Codec.Decompress(block.Compression, compressed, (int)block.Size));
    }

    private static void Copy(Stream input, Stream output, long count, byte[] buffer)
    {
        while (count > 0)
        {
            int n = input.Read(buffer, 0, (int)Math.Min(buffer.Length, count));
            if (n is 0)
            {
                throw new InvalidDataException("bundle block is shorter than its block info");
            }

            output.Write(buffer, 0, n);
            count -= n;
        }
    }

    /// <param name="FileOffset">Where the block starts in the file.</param>
    /// <param name="DataOffset">
    /// Where the block's bytes start in the bundle's data, once decompressed.
    /// </param>
    private sealed record Block(
        long FileOffset,
        long DataOffset,
        uint Size,
        uint CompressedSize,
        BundleCompression Compression)
    {
        public static Block Read(
            ref BigEndianReader reader, BundleHeader header, long nextFileOffset, long uncompressedOffset)
        {
            uint size = reader.UInt32();
            uint compressedSize = reader.UInt32();
            BundleCompression type = (BundleCompression)(reader.UInt16() & 0x3F);
            if (type is not (BundleCompression.NONE or BundleCompression.LZMA
                             or BundleCompression.LZ4 or BundleCompression.LZ4_HC))
            {
                throw new InvalidDataException($"unsupported block compression {(int)type}");
            }

            // Version 9 gives each block's offset from the start of the data,
            // because it aligns each block to 16 bytes. Earlier versions store
            // the blocks one after another.
            long fileOffset = header.Version >= 9 ? header.DataOffset + reader.Int64() : nextFileOffset;
            return new Block(fileOffset, uncompressedOffset, size, compressedSize, type);
        }
    }

    /// <param name="Offset">
    /// Where the entry starts in the bundle's data.
    /// </param>
    private sealed record Entry(string Name, long Offset, long Size, BundleEntryFlags Flags)
    {
        public static Entry Read(ref BigEndianReader reader, long uncompressed)
        {
            long offset = reader.Int64();
            long size = reader.Int64();
            BundleEntryFlags flags = (BundleEntryFlags)reader.UInt32();
            string name = reader.String();
            if (offset < 0 || size < 0 || offset > uncompressed - size)
            {
                throw new InvalidDataException($"entry {name} lies outside the data");
            }

            return new Entry(name, offset, size, flags);
        }
    }
}
