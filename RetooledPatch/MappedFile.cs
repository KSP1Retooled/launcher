using System.IO.MemoryMappedFiles;

namespace KSP.Retooled.Patch;

/// <summary>
/// A read-only view of a whole file, of any size, backed by the OS page cache
/// instead of the managed heap, so scanning gigabytes of stock and build files
/// costs address space rather than memory.
/// </summary>
internal sealed unsafe class MappedFile : IDisposable
{
    private readonly MemoryMappedFile map;
    private readonly byte* pointer;
    private readonly MemoryMappedViewAccessor view;

    public MappedFile(string path, long length)
    {
        if (length <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(length), $"{path}: cannot map {length} bytes");
        }

        this.Length = length;
        this.map    = MemoryMappedFile.CreateFromFile(path, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
        this.view   = this.map.CreateViewAccessor(0, length, MemoryMappedFileAccess.Read);
        byte* p = null;
        this.view.SafeMemoryMappedViewHandle.AcquirePointer(ref p);
        this.pointer = p + this.view.PointerOffset;
    }

    public long Length { get; }

    public ReadOnlySpan<byte> Slice(long offset, int length)
    {
        if (offset < 0 || length < 0 || offset > this.Length - length)
        {
            throw new ArgumentOutOfRangeException(
                nameof(offset), $"{offset}+{length} is outside {this.Length} bytes");
        }

        return new ReadOnlySpan<byte>(this.pointer + offset, length);
    }

    public void Dispose()
    {
        this.view.SafeMemoryMappedViewHandle.ReleasePointer();
        this.view.Dispose();
        this.map.Dispose();
    }
}
