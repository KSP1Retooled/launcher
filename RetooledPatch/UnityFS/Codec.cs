using System.Buffers.Binary;
using K4os.Compression.LZ4;
using LzmaNet;

namespace KSP.Retooled.Patch.UnityFS;

/// <summary>
/// Compresses and decompresses the blocks of a UnityFS file.
/// </summary>
internal static class Codec
{
    /// <summary>
    /// The LZMA preset (0 to 9) for bundles that an apply rebuilds.
    /// </summary>
    private const int LZMA_PRESET = 6;

    /// <summary>
    /// Unity stores an LZMA block as the 5 bytes of LZMA properties and then
    /// the raw stream. The .lzma format that Lzma.Net reads and writes has the
    /// uncompressed size, as 8 bytes, between the two.
    /// </summary>
    private const int LZMA_PROPERTIES_SIZE = 5, LZMA_ALONE_HEADER_SIZE = 13;

    /// <summary>
    /// The largest block that <see cref="CompressLzma"/> can compress.
    /// </summary>
    public static long MaxLzmaSize => Array.MaxLength;

    /// <summary>
    /// Decompresses <paramref name="compressed"/>, which holds
    /// <paramref name="size"/> bytes once decompressed.
    /// </summary>
    /// <exception cref="InvalidDataException">The data is corrupt.</exception>
    public static byte[] Decompress(CompressionType type, byte[] compressed, int size)
    {
        switch (type)
        {
            case CompressionType.NONE:
                if (compressed.Length != size)
                    throw new InvalidDataException("uncompressed block has the wrong size");

                return compressed;

            case CompressionType.LZ4:
            case CompressionType.LZ4_HC:
                byte[] decoded = new byte[size];
                if (LZ4Codec.Decode(compressed, decoded) != size)
                    throw new InvalidDataException("LZ4 block is corrupt");

                return decoded;

            case CompressionType.LZMA:
                using (Stream stream = OpenLzma(compressed, size))
                {
                    byte[] bytes = new byte[size];
                    ReadAll(stream, bytes);
                    return bytes;
                }

            default:
                throw new InvalidDataException($"unsupported compression {(int)type}");
        }
    }

    /// <summary>
    /// A stream of the bytes that an LZMA block holds once decompressed.
    /// </summary>
    public static Stream OpenLzma(byte[] compressed, long size)
    {
        if (compressed.Length < LZMA_PROPERTIES_SIZE)
            throw new InvalidDataException("LZMA block is too short");

        byte[] alone = new byte[compressed.Length + LZMA_ALONE_HEADER_SIZE - LZMA_PROPERTIES_SIZE];
        compressed.AsSpan(0, LZMA_PROPERTIES_SIZE).CopyTo(alone);
        BinaryPrimitives.WriteInt64LittleEndian(alone.AsSpan(LZMA_PROPERTIES_SIZE), size);
        compressed.AsSpan(LZMA_PROPERTIES_SIZE).CopyTo(alone.AsSpan(LZMA_ALONE_HEADER_SIZE));
        LzmaAloneDecompressStream lzma = new(new MemoryStream(alone), null!, false);
        return new LzmaErrors(lzma);
    }

    /// <summary>
    /// Compresses <paramref name="input"/> as one LZMA block and writes the
    /// block to <paramref name="output"/>.
    /// </summary>
    public static void CompressLzma(Stream input, Stream output)
    {
        using MemoryStream alone = new();
        using (LzmaAloneCompressStream lzma = new(alone, LZMA_PRESET, true))
            input.CopyTo(lzma);

        // Leave out the uncompressed size, which Unity keeps in the block info.
        ReadOnlySpan<byte> bytes = alone.GetBuffer().AsSpan(0, (int)alone.Length);
        output.Write(bytes[..LZMA_PROPERTIES_SIZE]);
        output.Write(bytes[LZMA_ALONE_HEADER_SIZE..]);
    }

    /// <summary>
    /// Compresses <paramref name="input"/> into <paramref name="output"/>,
    /// which must hold <see cref="LZ4Codec.MaximumOutputSize"/> bytes. Returns
    /// the size of the compressed data.
    /// </summary>
    public static int CompressLz4(ReadOnlySpan<byte> input, Span<byte> output, bool hc) =>
        LZ4Codec.Encode(input, output, hc ? LZ4Level.L09_HC : LZ4Level.L00_FAST);

    private static void ReadAll(Stream stream, Span<byte> buffer)
    {
        while (!buffer.IsEmpty)
        {
            int n = stream.Read(buffer);
            if (n is 0)
                throw new InvalidDataException("compressed block ends early");

            buffer = buffer[n..];
        }
    }

    /// <summary>
    /// Passes reads through to an LZMA stream, and reports its errors as
    /// <see cref="InvalidDataException"/>.
    /// </summary>
    private sealed class LzmaErrors(Stream inner) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            try
            {
                return inner.Read(buffer);
            }
            catch (LzmaException e)
            {
                throw new InvalidDataException($"LZMA block is corrupt: {e.Message}", e);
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
                inner.Dispose();

            base.Dispose(disposing);
        }
    }
}
