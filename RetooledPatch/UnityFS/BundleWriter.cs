using System.Buffers;
using System.Threading.Tasks.Dataflow;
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
        List<(string Name, long Offset, long Size, BundleEntryFlags Flags)> directory = [];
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

        BundleFlags flags = layout.Flags
                          | BundleFlags.BLOCKS_AND_DIRECTORY_COMBINED
                          | (BundleFlags)BundleCompression.LZ4_HC;

        using FileStream file = new(
            path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20);
        BigEndianWriter writer = new(file);

        // The header holds the size of the whole file, so work out where the
        // info and the data go before writing it.
        long headerSize = 8 + 4 + Utf8Size(layout.GenerationVersion)
                        + Utf8Size(layout.EngineVersion) + 8 + 4 + 4 + 4;
        long infoOffset = layout.Version >= 7 ? Align16(headerSize) : headerSize;
        long dataOffset = infoOffset + infoLength;
        if (flags.HasFlag(BundleFlags.BLOCK_INFO_NEEDS_PADDING_AT_START))
        {
            dataOffset = Align16(dataOffset);
        }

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
    /// <param name="files">Files to compress</param>
    /// <param name="hc">If HC compression should be used</param>
    /// <param name="aligned">Whether each block starts at a multiple of 16 bytes</param>
    /// <param name="output">Output stream</param>
    private static List<BlockRecord> CompressLz4(List<string> files, bool hc, bool aligned, Stream output)
    {
        BundleCompression type = hc ? BundleCompression.LZ4_HC : BundleCompression.LZ4;
        List<BlockRecord> blocks = [];
        int window = Environment.ProcessorCount * 4;
        TransformBlock<LZ4Block, LZ4Block> compressor = new(
            block =>
            {
                block.CompressedLength = Codec.CompressLz4(
                    block.Data.AsSpan(0, block.Length), block.Compressed, hc);
                return block;
            },
            new ExecutionDataflowBlockOptions
            {
                MaxDegreeOfParallelism = Environment.ProcessorCount,
                BoundedCapacity = window,
                EnsureOrdered = true
            }
        );

        int pending = 0;
        LZ4Block WriteNext()
        {
            LZ4Block block = compressor.Receive();
            if (aligned)
            {
                Pad(output, Align16(output.Position));
            }

            // A block that doesn't get smaller is stored uncompressed, as Unity
            // does.
            bool smaller = block.CompressedLength > 0 && block.CompressedLength < block.Length;
            ReadOnlySpan<byte> stored = smaller
                ? block.Compressed.AsSpan(0, block.CompressedLength)
                : block.Data.AsSpan(0, block.Length);

            BundleCompression storedType = smaller ? type : BundleCompression.NONE;
            blocks.Add(new BlockRecord(
                (uint)block.Length, (uint)stored.Length, (ushort)storedType, output.Position));
            output.Write(stored);

            pending--;
            return block;
        }

        List<byte[]> buffers = [];
        byte[] Rent(int size)
        {
            byte[] buffer = ArrayPool<byte>.Shared.Rent(size);
            buffers.Add(buffer);
            return buffer;
        }

        try
        {
            using ConcatenatedFiles input = new(files);
            while (true)
            {
                // Once the window is full, write the oldest block and reuse its buffers.
                LZ4Block block = pending == window
                    ? WriteNext()
                    : new LZ4Block(Rent(LZ4_BLOCK_SIZE), Rent(LZ4Codec.MaximumOutputSize(LZ4_BLOCK_SIZE)));
                block.Length = input.ReadAtLeast(
                    block.Data.AsSpan(0, LZ4_BLOCK_SIZE), LZ4_BLOCK_SIZE, throwOnEndOfStream: false);
                if (block.Length == 0)
                {
                    break;
                }

                // Post can decline a block even when pending < window: Receive
                // returns before the block's bounding count drops. SendAsync waits
                // for room instead.
                if (!compressor.SendAsync(block).GetAwaiter().GetResult())
                {
                    // The compressor only declines once it has faulted.
                    compressor.Completion.GetAwaiter().GetResult();
                    throw new InvalidOperationException("LZ4 compressor declined a block");
                }

                pending++;
            }

            while (pending > 0)
            {
                WriteNext();
            }
        }
        catch (Exception error)
        {
            ((IDataflowBlock)compressor).Fault(error);
            throw;
        }
        finally
        {
            // Even after a fault, a worker can still be using a rented buffer.
            compressor.Complete();
            try
            {
                compressor.Completion.GetAwaiter().GetResult();
            }
            finally
            {
                foreach (byte[] buffer in buffers)
                {
                    ArrayPool<byte>.Shared.Return(buffer);
                }
            }
        }

        return blocks;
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

        const ushort FLAGS = (ushort)BundleCompression.LZMA | STREAMED;
        return [new BlockRecord((uint)size, (uint)output.Length, FLAGS, 0)];
    }

    private static byte[] InfoBytes(
        List<BlockRecord> blocks,
        List<(string Name, long Offset, long Size, BundleEntryFlags Flags)> directory,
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
            {
                writer.Int64(block.Offset);
            }
        }

        writer.Int32(directory.Count);
        foreach ((string name, long offset, long size, BundleEntryFlags flags) in directory)
        {
            writer.Int64(offset);
            writer.Int64(size);
            writer.UInt32((uint)flags);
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
        {
            stream.WriteByte(0);
        }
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
    private sealed class LZ4Block(byte[] data, byte[] compressed)
    {
        public byte[] Data { get; } = data;
        public byte[] Compressed { get; } = compressed;
        public int Length { get; set; }
        public int CompressedLength { get; set; }
    }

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
            if (count <= 0) return 0;

            while (true)
            {
                if (this.current is null)
                {
                    if (this.next == files.Count)
                    {
                        return 0;
                    }

                    this.current = File.OpenRead(files[this.next++]);
                }

                int n = this.current.Read(buffer, offset, count);
                if (n > 0)
                {
                    return n;
                }

                this.current.Dispose();
                this.current = null;
            }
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
            {
                this.current?.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
