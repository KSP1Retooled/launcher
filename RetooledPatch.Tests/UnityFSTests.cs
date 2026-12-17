using System.Buffers.Binary;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using KSP.Retooled.Patch.Models.Manifest;
using KSP.Retooled.Patch.UnityFS;
using Xunit;

namespace KSP.Retooled.Patch.Tests;

/// <summary>
/// The UnityFS reader and writer, checked against AssetsTools.NET where it
/// supports the format version.
/// </summary>
public sealed class UnityFSTests : IDisposable
{
    private const BundleFlags COMBINED = BundleFlags.BLOCKS_AND_DIRECTORY_COMBINED;

    private const BundleFlags COMBINED_AND_PADDED = COMBINED | BundleFlags.BLOCK_INFO_NEEDS_PADDING_AT_START;

    private readonly Dictionary<string, byte[]> entries;
    private readonly string root = Directory.CreateTempSubdirectory("retooled-unityfs-").FullName;

    public UnityFSTests()
    {
        Random rng = new(11);

        // Compressible, so that most blocks are stored compressed, with an
        // incompressible stretch that gets stored as it is.
        byte[] Content(int size)
        {
            byte[] bytes = new byte[size];
            for (int i = 0; i < size; i += 64)
            {
                byte[] run = new byte[16];
                rng.NextBytes(run);
                for (int j = i; j < Math.Min(size, i + 64); j++)
                {
                    bytes[j] = run[(j - i) % 16];
                }
            }

            rng.NextBytes(bytes.AsSpan(size / 3, Math.Min(size / 3, 200_000)));
            return bytes;
        }

        this.entries = new Dictionary<string, byte[]>
        {
            ["CAB-0123"] = Content(700_000),
            ["CAB-0123.resS"] = Content(300_000),
            ["CAB-0123.resource"] = []
        };

        foreach ((string name, byte[] bytes) in this.entries)
        {
            File.WriteAllBytes(this.EntryFile(name), bytes);
        }
    }

    public void Dispose() => Directory.Delete(this.root, true);

    private string EntryFile(string name) => Path.Combine(this.root, name + ".bin");

    private BundleLayout Layout(
        uint version, BundleCompression compression, BundleFlags flags)
    {
        return new()
        {
            Version = version,
            GenerationVersion = "5.x.x",
            EngineVersion = "6000.7.0b11",
            Flags = flags,
            Compression = compression,
            Entries =
            [
                ..this.entries.Keys.Select(n => new BundleEntry
                {
                    Name  = n,
                    Flags = BundleEntryFlags.SERIALIZED_FILE
                })
            ]
        };
    }


    private static Dictionary<string, byte[]> ReadOurs(string path)
    {
        using BundleFile bundle = BundleFile.Open(path)!;
        Dictionary<string, MemoryStream> outputs =
            bundle.Entries.ToDictionary(e => e.Name, _ => new MemoryStream());
        bundle.Extract(outputs.ToDictionary(o => o.Key, Stream (o) => o.Value));
        return outputs.ToDictionary(o => o.Key, o => o.Value.ToArray());
    }

    private static Dictionary<string, byte[]> ReadAssetsTools(string path)
    {
        using FileStream file = File.OpenRead(path);
        AssetBundleFile bundle = new();
        bundle.Read(new AssetsFileReader(file));
        if (bundle.DataIsCompressed)
        {
            bundle = BundleHelper.UnpackBundle(bundle);
        }

        Dictionary<string, byte[]> read = [];
        foreach (AssetBundleDirectoryInfo entry in bundle.BlockAndDirInfo.DirectoryInfos)
        {
            byte[] bytes = new byte[entry.DecompressedSize];
            bundle.DataReader.BaseStream.Position = entry.Offset;
            bundle.DataReader.BaseStream.ReadExactly(bytes);
            read[entry.Name] = bytes;
        }

        bundle.Close();
        return read;
    }

    private void AssertSameEntries(Dictionary<string, byte[]> read)
    {
        Assert.Equal(this.entries.Keys.Order(), read.Keys.Order());
        foreach ((string name, byte[] bytes) in this.entries)
        {
            Assert.True(bytes.AsSpan().SequenceEqual(read[name]), name);
        }
    }

    [Theory]
    [InlineData(BundleCompression.LZ4)]
    [InlineData(BundleCompression.LZ4_HC)]
    [InlineData(BundleCompression.LZMA)]
    public void AssetsToolsReadsAVersion7BundleThatWeWrite(BundleCompression compression)
    {
        string path = Path.Combine(this.root, "bundle");

        BundleWriter.Write(path, this.Layout(7, compression, COMBINED), this.EntryFile);

        AssertSameEntries(ReadAssetsTools(path));
        using BundleFile bundle = BundleFile.Open(path)!;
        Assert.Equal(compression, bundle.Layout!.Compression);
    }

    [Theory]
    [InlineData(6u, AssetBundleCompressionType.LZMA)]
    [InlineData(7u, AssetBundleCompressionType.LZ4)]
    [InlineData(7u, AssetBundleCompressionType.None)]
    public void WeReadABundleThatAssetsToolsWrites(
        uint version, AssetBundleCompressionType compression)
    {
        AssetBundleFile bundle = new()
        {
            Header = new AssetBundleHeader
            {
                Signature         = "UnityFS",
                Version           = version,
                GenerationVersion = "5.x.x",
                EngineVersion     = "2019.4.18f1",
                FileStreamHeader  = new AssetBundleFSHeader
                {
                    Flags = AssetBundleFSHeaderFlags.HasDirectoryInfo
                }
            },
            BlockAndDirInfo = new AssetBundleBlockAndDirInfo
            {
                DirectoryInfos =
                [
                    ..this.entries.Select(e =>
                    {
                        AssetBundleDirectoryInfo info =
                            AssetBundleDirectoryInfo.Create(e.Key, true);
                        info.SetNewData(e.Value);
                        return info;
                    })
                ]
            }
        };

        using MemoryStream unpacked = new();
        bundle.Write(new AssetsFileWriter(unpacked));
        unpacked.Position = 0;
        AssetBundleFile written = new();
        written.Read(new AssetsFileReader(unpacked));
        string path = Path.Combine(this.root, "bundle");
        using (FileStream file = File.Create(path))
        {
            written.Pack(new AssetsFileWriter(file), compression, false);
        }

        AssertSameEntries(ReadOurs(path));
    }

    [Theory]
    [InlineData(BundleCompression.LZ4_HC)]
    [InlineData(BundleCompression.LZMA)]
    public void AVersion9BundleRoundTrips(BundleCompression compression)
    {
        string path = Path.Combine(this.root, "bundle");

        BundleWriter.Write(path, this.Layout(9, compression, COMBINED_AND_PADDED), this.EntryFile);

        AssertSameEntries(ReadOurs(path));
        using BundleFile bundle = BundleFile.Open(path)!;
        Assert.Equal(9u, bundle.Layout!.Version);
        Assert.Equal(COMBINED_AND_PADDED, bundle.Layout.Flags);

        // The header's flags and, with the padding flag, a data section that
        // starts at a multiple of 16.
        byte[] head = File.ReadAllBytes(path);
        int flags = 8 + 4 + "5.x.x\0".Length + "6000.7.0b11\0".Length + 8 + 4 + 4;
        Assert.Equal(0x243u, BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(flags)));
    }

    [Fact]
    public void AnUnknownVersionIsRejected()
    {
        string path = Path.Combine(this.root, "bundle");
        BundleWriter.Write(path, this.Layout(7, BundleCompression.LZ4, COMBINED), this.EntryFile);
        byte[] bytes = File.ReadAllBytes(path);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(8), 10);
        File.WriteAllBytes(path, bytes);

        InvalidDataException error =
            Assert.Throws<InvalidDataException>(() => BundleFile.Open(path));

        Assert.Contains("version 10", error.Message);
    }
}
