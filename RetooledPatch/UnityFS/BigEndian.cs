using System.Buffers.Binary;
using System.Text;

namespace KSP.Retooled.Patch.UnityFS;

/// <summary>
/// Reads the big-endian values of a UnityFS header or of its block and
/// directory info.
/// </summary>
/// <exception cref="InvalidDataException">
/// A value runs past the end.
/// </exception>
internal ref struct BigEndianReader(ReadOnlySpan<byte> bytes)
{
    private readonly ReadOnlySpan<byte> bytes = bytes;

    public int Position { get; private set; }

    public readonly bool AtEnd => this.Position == this.bytes.Length;

    public ReadOnlySpan<byte> Bytes(int count)
    {
        if (count < 0 || count > this.bytes.Length - this.Position)
        {
            throw new InvalidDataException("UnityFS data ends early");
        }

        ReadOnlySpan<byte> read = this.bytes.Slice(this.Position, count);
        this.Position += count;
        return read;
    }

    public ushort UInt16() => BinaryPrimitives.ReadUInt16BigEndian(Bytes(2));

    public int Int32() => BinaryPrimitives.ReadInt32BigEndian(Bytes(4));

    public uint UInt32() => BinaryPrimitives.ReadUInt32BigEndian(Bytes(4));

    public long Int64() => BinaryPrimitives.ReadInt64BigEndian(Bytes(8));

    /// <summary>
    /// Reads a UTF-8 string that ends with a zero byte.
    /// </summary>
    public string String()
    {
        int length = this.bytes[this.Position..].IndexOf((byte)0);
        if (length < 0)
        {
            throw new InvalidDataException("UnityFS string has no end");
        }

        string value = Encoding.UTF8.GetString(Bytes(length));
        this.Position++;
        return value;
    }
}

/// <summary>
/// Writes the big-endian values of a UnityFS header or of its block and
/// directory info.
/// </summary>
internal sealed class BigEndianWriter(Stream output)
{
    public void Bytes(ReadOnlySpan<byte> bytes) => output.Write(bytes);

    public void UInt16(ushort value)
    {
        Span<byte> bytes = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, value);
        output.Write(bytes);
    }

    public void Int32(int value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        output.Write(bytes);
    }

    public void UInt32(uint value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        output.Write(bytes);
    }

    public void Int64(long value)
    {
        Span<byte> bytes = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(bytes, value);
        output.Write(bytes);
    }

    /// <summary>
    /// Writes <paramref name="value"/> as UTF-8, followed by a zero byte.
    /// </summary>
    public void String(string value)
    {
        output.Write(Encoding.UTF8.GetBytes(value));
        output.WriteByte(0);
    }
}
