using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace KSP.Retooled.Patch;

public static partial class PatchBuilder
{
    /// <summary>
    /// A run of target bytes identical to <see cref="Length"/> bytes of <see cref="Source"/> at
    /// <see cref="SourceOffset"/>.
    /// </summary>
    private readonly record struct CopyRun(long Start, long Length, FileEntry Source, long SourceOffset)
    {
        public long End => this.Start + this.Length;
    }

    /// <summary>
    /// Finds target runs that are byte-identical to stock content anywhere in scope. Unity relocates texture, mesh and
    /// audio payloads between files and offsets but mostly keeps their bytes, so chunks cut by a content-defined (gear)
    /// hash line up on both sides regardless of position; each hit is verified and extended byte by byte.
    /// </summary>
    private sealed class CopyMatcher : IDisposable
    {
        private const int MIN_CHUNK = 4 << 10, MAX_CHUNK = 128 << 10;
        private const ulong CUT_MASK = (1UL << 14) - 1;
        /// <summary>
        /// Shorter runs cost more manifest than they save.
        /// </summary>
        private const int MIN_RUN = 1 << 10;

        private static readonly ulong[] Gear = MakeGear();
        private readonly ConcurrentDictionary<FileEntry, Lazy<MappedFile>> contents = new();

        private readonly Dictionary<(UInt128 Hash, int Length), (FileEntry File, long Offset)> index = new();

        /// <summary>
        /// The most bytes that the matcher reads through one span.
        /// </summary>
        private readonly long window;

        /// <summary>
        /// Indexes stock files in order; on duplicate content the earlier file wins, so pass core files first.
        /// </summary>
        public CopyMatcher(IReadOnlyList<FileEntry> stock, long window)
        {
            // A span can't reach past 2 GB, and Unity writes .resS files larger
            // than that, so every scan goes through spans of at most a window.
            this.window = Math.Clamp(window, 1, int.MaxValue);

            List<(UInt128, int, long)>[] chunks = new List<(UInt128, int, long)>[stock.Count];
            ParallelOptions options = new() { MaxDegreeOfParallelism = Environment.ProcessorCount };
            Parallel.For(0, stock.Count, options, i =>
            {
                MappedFile file = Contents(stock[i]);
                List<(UInt128, int, long)> list = chunks[i] = [];
                foreach ((long offset, int length) in Chunks(file))
                {
                    list.Add((Hash(file.Slice(offset, length)), length, offset));
                }
            });

            for (int i = 0; i < stock.Count; i++)
            {
                foreach ((UInt128 hash, int length, long offset) in chunks[i])
                {
                    this.index.TryAdd((hash, length), (stock[i], offset));
                }
            }
        }

        public int Count => this.index.Count;

        public void Dispose()
        {
            foreach (Lazy<MappedFile> mapped in this.contents.Values)
            {
                mapped.Value.Dispose();
            }
        }

        public List<CopyRun> Match(FileEntry file, Func<FileEntry, bool> inScope)
        {
            using MappedFile target = new(file.full, file.size);
            List<CopyRun> runs = [];
            long coveredTo = 0;
            foreach ((long offset, int length) in Chunks(target))
            {
                if (offset + length <= coveredTo)
                {
                    continue;
                }

                ReadOnlySpan<byte> chunk = target.Slice(offset, length);
                if (!this.index.TryGetValue((Hash(chunk), length), out (FileEntry File, long Offset) hit))
                {
                    continue;
                }

                if (!inScope(hit.File))
                {
                    continue;
                }

                MappedFile source = Contents(hit.File);
                if (!chunk.SequenceEqual(source.Slice(hit.Offset, length)))
                {
                    continue;
                }

                // a chunk can straddle the end of the previous run; only the uncovered part is new
                long start = Math.Max(offset, coveredTo);
                long sourceStart = hit.Offset + (start - offset);
                long limit = Math.Min(start - coveredTo, sourceStart);
                long back = CommonSuffixLength(target, start, source, sourceStart, limit);
                start -= back;
                sourceStart -= back;

                long end = offset + length;
                end += CommonPrefixLength(target, end, source, hit.Offset + length);

                if (end - start >= MIN_RUN)
                {
                    runs.Add(new CopyRun(start, end - start, hit.File, sourceStart));
                }

                coveredTo = end;
            }

            return runs;
        }

        /// <summary>
        /// Counts the bytes from <paramref name="aOffset"/> in
        /// <paramref name="a"/> that equal those from
        /// <paramref name="bOffset"/> in <paramref name="b"/>.
        /// </summary>
        private long CommonPrefixLength(MappedFile a, long aOffset, MappedFile b, long bOffset)
        {
            long limit = Math.Min(a.Length - aOffset, b.Length - bOffset);
            long matched = 0;
            while (matched < limit)
            {
                int count = (int)Math.Min(this.window, limit - matched);
                ReadOnlySpan<byte> x = a.Slice(aOffset + matched, count);
                int n = x.CommonPrefixLength(b.Slice(bOffset + matched, count));
                matched += n;
                if (n < count)
                {
                    break;
                }
            }

            return matched;
        }

        /// <summary>
        /// Counts the bytes before <paramref name="aEnd"/> in
        /// <paramref name="a"/>, up to <paramref name="limit"/>, that equal
        /// those before <paramref name="bEnd"/> in <paramref name="b"/>.
        /// </summary>
        private long CommonSuffixLength(MappedFile a, long aEnd, MappedFile b, long bEnd,
                                        long limit)
        {
            long matched = 0;
            while (matched < limit)
            {
                int count = (int)Math.Min(this.window, limit - matched);
                ReadOnlySpan<byte> x = a.Slice(aEnd - matched - count, count);
                ReadOnlySpan<byte> y = b.Slice(bEnd - matched - count, count);
                int i = count;
                while (i > 0 && x[i - 1] == y[i - 1])
                {
                    i--;
                }

                matched += count - i;
                if (i > 0)
                {
                    break;
                }
            }

            return matched;
        }

        private MappedFile Contents(FileEntry file) => this.contents.GetOrAdd(file, f => new Lazy<MappedFile>(() => new MappedFile(f.full, f.size))).Value;

        private static UInt128 Hash(ReadOnlySpan<byte> bytes)
        {
            Span<byte> digest = stackalloc byte[32];
            SHA256.HashData(bytes, digest);
            return new UInt128(BitConverter.ToUInt64(digest), BitConverter.ToUInt64(digest[8..]));
        }

        /// <summary>
        /// Cuts a file into content-defined chunks.
        /// </summary>
        private List<(long Offset, int Length)> Chunks(MappedFile file)
        {
            List<(long, int)> chunks = new((int)(file.Length / (16 << 10)) + 1);
            long start = 0;
            ulong h = 0;

            // The cut state carries over from one span to the next, so the
            // cuts are the same as one pass over the whole file would make.
            for (long spanStart = 0; spanStart < file.Length; spanStart += this.window)
            {
                int spanLength = (int)Math.Min(this.window, file.Length - spanStart);
                ReadOnlySpan<byte> data = file.Slice(spanStart, spanLength);
                for (int i = 0; i < data.Length; i++)
                {
                    h = (h << 1) + Gear[data[i]];
                    int length = (int)(spanStart + i - start) + 1;
                    if ((length >= MIN_CHUNK && (h & CUT_MASK) is 0) || length >= MAX_CHUNK)
                    {
                        chunks.Add((start, length));
                        start = spanStart + i + 1;
                        h = 0;
                    }
                }
            }

            if (start < file.Length)
            {
                chunks.Add((start, (int)(file.Length - start)));
            }

            return chunks;
        }

        private static ulong[] MakeGear()
        {
            ulong[] gear = new ulong[256];
            Random rng = new(0x5EED);
            for (int i = 0; i < gear.Length; i++)
            {
                gear[i] = (ulong)rng.NextInt64() ^ ((ulong)rng.Next() << 63);
            }

            return gear;
        }
    }
}
