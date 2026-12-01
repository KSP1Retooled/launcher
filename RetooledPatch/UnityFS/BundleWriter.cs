using System.Buffers;
using K4os.Compression.LZ4;
using KSP.Retooled.Patch.Models.Manifest;

namespace KSP.Retooled.Patch.UnityFS;

/// <summary>
/// Writes UnityFS asset bundles.
/// </summary>
internal static class BundleWriter
{
    /// <summary>
    /// The size of each block of an LZ4 bundle's data before it is compressed.
    /// </summary>
    private const int LZ4_BLOCK_SIZE = 128 << 10;

    /// <summary>
    /// The block flag that Unity sets on the single block of an LZMA bundle.
    /// </summary>
    private const ushort STREAMED = 0x40;

    /// <summary>
    /// Writes a bundle to <paramref name="path"/> with the header and
    /// compression in <paramref name="layout"/>. Each entry holds the content
    /// of the file that <paramref name="entryFile"/> returns for its name.
    /// </summary>
    public static void Write(string path, BundleLayout layout, Func<string, string> entryFile)
    {
        // The entries' data is stored one after another, in the order of the
        // directory.
        List<string> files = [];
        List<(string Name, long Offset, long Size, uint Flags)> directory = [];
        long offset = 0;
        foreach (BundleEntry entry in layout.Entries)
        {
            string content = entryFile(entry.Name);
            long size = new FileInfo(content).Length;
            files.Add(content);
            directory.Add((entry.Name, offset, size, entry.Flags));
            offset += size;
        }

        // The block and directory info comes before the data, and its size
        // depends on how well each block compresses, so the blocks go to a
        // temporary file first.
        using FileStream data = TempFile();
        bool aligned = layout.Version >= 9;
        List<BlockRecord> blocks = layout.Compression is BundleCompression.LZMA
            ? CompressLzma(files, data)
            : CompressLz4(files, layout.Compression is BundleCompression.LZ4_HC, aligned, data);

        byte[] info = InfoBytes(blocks, directory, aligned);
        byte[] infoCompressed = new byte[LZ4Codec.MaximumOutputSize(info.Length)];
        int infoLength = Codec.CompressLz4(info, infoCompressed, true);

        ArchiveFlags flags = (ArchiveFlags)layout.Flags
                           | ArchiveFlags.BLOCKS_AND_DIRECTORY_COMBINED
                           | (ArchiveFlags)CompressionType.LZ4_HC;

        using FileStream file = new(
            path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20);
        BigEndianWriter writer = new(file);

        // The header holds the size of the whole file, so work out where the
        // info and the data go before writing it.
        long headerSize = 8 + 4 + Utf8Size(layout.GenerationVersion)
                        + Utf8Size(layout.EngineVersion) + 8 + 4 + 4 + 4;
        long infoOffset = layout.Version >= 7 ? Align16(headerSize) : headerSize;
        long dataOffset = infoOffset + infoLength;
        if (flags.HasFlag(ArchiveFlags.BLOCK_INFO_NEEDS_PADDING_AT_START))
            dataOffset = Align16(dataOffset);

        writer.Bytes("UnityFS\0"u8);
        writer.UInt32(layout.Version);
        writer.String(layout.GenerationVersion);
        writer.String(layout.EngineVersion);
        writer.Int64(dataOffset + data.Length);
        writer.UInt32((uint)infoLength);
        writer.UInt32((uint)info.Length);
        writer.UInt32((uint)flags);

        Pad(file, infoOffset);
        file.Write(infoCompressed, 0, infoLength);
        Pad(file, dataOffset);
        data.Position = 0;
        data.CopyTo(file);
    }

    /// <summary>
    /// Compresses the contents of <paramref name="files"/>, one after another,
    /// in blocks of <see cref="LZ4_BLOCK_SIZE"/> bytes, and writes the blocks
    /// to <paramref name="output"/>.
    /// </summary>
    /// <param name="aligned">
    /// Whether each block starts at a multiple of 16 bytes.
    /// </param>
    private static List<BlockRecord> CompressLz4(
        List<string> files, bool hc, bool aligned, Stream output)
    {
        CompressionType type = hc ? CompressionType.LZ4_HC : CompressionType.LZ4;
        List<BlockRecord> blocks = [];

        void Write(LZ4Block block)
        {
            if (aligned)
                Pad(output, Align16(output.Position));

            // A block that doesn't get smaller is stored uncompressed, as Unity
            // does.
            bool smaller = block.CompressedLength > 0 && block.CompressedLength < block.Length;
            ReadOnlySpan<byte> stored = smaller
                ? block.Compressed.AsSpan(0, block.CompressedLength)
                : block.Data.AsSpan(0, block.Length);

            CompressionType storedType = smaller ? type : CompressionType.NONE;
            blocks.Add(new BlockRecord(
                (uint)block.Length, (uint)stored.Length, (ushort)storedType, output.Position));
            output.Write(stored);

            ArrayPool<byte>.Shared.Return(block.Data);
            ArrayPool<byte>.Shared.Return(block.Compressed);
        }

        // Each block is compressed on its own, so the blocks are compressed in
        // parallel, and written in the order that they were read. Reading
        // waits while a window of blocks is waiting to be written, so that
        // only that window is in memory.
        int window = Environment.ProcessorCount * 4;
        Queue<Task<LZ4Block>> pending = new();
        foreach ((byte[] data, int length) in ReadBlocks(files))
        {
            if (pending.Count == window)
                Write(pending.Dequeue().GetAwaiter().GetResult());

            pending.Enqueue(Task.Run(() => CompressBlock(data, length, hc)));
        }

        while (pending.Count > 0)
            Write(pending.Dequeue().GetAwaiter().GetResult());

        return blocks;
    }

    private static LZ4Block CompressBlock(byte[] data, int length, bool hc)
    {
        byte[] compressed = ArrayPool<byte>.Shared.Rent(LZ4Codec.MaximumOutputSize(length));
        int compressedLength = Codec.CompressLz4(data.AsSpan(0, length), compressed, hc);
        return new LZ4Block(data, length, compressed, compressedLength);
    }

    /// <summary>
    /// The contents of <paramref name="files"/>, one after another, in blocks
    /// of <see cref="LZ4_BLOCK_SIZE"/> bytes. The last block can be shorter.
    /// Each block is in an array from <see cref="ArrayPool{T}.Shared"/>, which
    /// can be longer than the block.
    /// </summary>
    private static IEnumerable<(byte[] Data, int Length)> ReadBlocks(List<string> files)
    {
        using ConcatenatedFiles input = new(files);
        while (true)
        {
            byte[] data = ArrayPool<byte>.Shared.Rent(LZ4_BLOCK_SIZE);
            int length = input.ReadAtLeast(data.AsSpan(0, LZ4_BLOCK_SIZE), LZ4_BLOCK_SIZE, false);
            if (length is 0)
            {
                ArrayPool<byte>.Shared.Return(data);
                yield break;
            }

            yield return (data, length);
        }
    }

    /// <summary>
    /// Compresses the contents of <paramref name="files"/>, one after another,
    /// as one LZMA block, and writes the block to <paramref name="output"/>.
    /// </summary>
    private static List<BlockRecord> CompressLzma(List<string> files, Stream output)
    {
        long size = files.Sum(f => new FileInfo(f).Length);
        using ConcatenatedFiles input = new(files);
        Codec.CompressLzma(input, output);

        ushort flags = (ushort)((ushort)CompressionType.LZMA | STREAMED);
        return [new BlockRecord((uint)size, (uint)output.Length, flags, 0)];
    }

    private static byte[] InfoBytes(
        List<BlockRecord> blocks,
        List<(string Name, long Offset, long Size, uint Flags)> directory,
        bool aligned)
    {
        using MemoryStream buffer = new();
        BigEndianWriter writer = new(buffer);

        // A hash of the data, which Unity leaves as zeros.
        writer.Bytes(new byte[16]);
        writer.Int32(blocks.Count);
        foreach (BlockRecord block in blocks)
        {
            writer.UInt32(block.Size);
            writer.UInt32(block.CompressedSize);
            writer.UInt16(block.Flags);
            if (aligned)
                writer.Int64(block.Offset);
        }

        writer.Int32(directory.Count);
        foreach ((string name, long offset, long size, uint flags) in directory)
        {
            writer.Int64(offset);
            writer.Int64(size);
            writer.UInt32(flags);
            writer.String(name);
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// Writes zeros to <paramref name="stream"/> until it reaches
    /// <paramref name="position"/>.
    /// </summary>
    private static void Pad(Stream stream, long position)
    {
        while (stream.Position < position)
            stream.WriteByte(0);
    }

    private static long Align16(long position) => (position + 15) & ~15L;

    private static int Utf8Size(string value) => System.Text.Encoding.UTF8.GetByteCount(value) + 1;

    private static FileStream TempFile() => new(
        Path.GetTempFileName(),
        FileMode.Create,
        FileAccess.ReadWrite,
        FileShare.None,
        1 << 16,
        FileOptions.DeleteOnClose);

    /// <param name="Offset">
    /// Where the block starts in the bundle's data.
    /// </param>
    private sealed record BlockRecord(
        uint Size, uint CompressedSize, ushort Flags, long Offset);

    /// <summary>
    /// A block of an LZ4 bundle's data, and the block once compressed. Both
    /// arrays come from <see cref="ArrayPool{T}.Shared"/>.
    /// </summary>
    /// <param name="CompressedLength">
    /// The size of the compressed block, which is 0 if it didn't compress.
    /// </param>
    private sealed record LZ4Block(
        byte[] Data, int Length, byte[] Compressed, int CompressedLength);

    /// <summary>
    /// Reads several files one after another, as if they were one file.
    /// </summary>
    private sealed class ConcatenatedFiles(List<string> files) : Stream
    {
        private FileStream? current;
        private int next;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            // An empty file reads nothing, so move on until a file has bytes
            // left or there are no files left.
            while (count > 0)
            {
                if (this.current is null)
                {
                    if (this.next == files.Count)
                        return 0;

                    this.current = File.OpenRead(files[this.next++]);
                }

                int n = this.current.Read(buffer, offset, count);
                if (n > 0)
                    return n;

                this.current.Dispose();
                this.current = null;
            }

            return 0;
        }

        public override void Flush() { }

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                this.current?.Dispose();

            base.Dispose(disposing);
        }
    }
}
