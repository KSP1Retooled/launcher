using System.Security.Cryptography;
using AssetsTools.NET;
using KSP.Retooled.Launcher.Common;
using KSP.Retooled.Patch.Exceptions;
using KSP.Retooled.Patch.Install;
using KSP.Retooled.Patch.Models.Journal;
using KSP.Retooled.Patch.Models.Manifest;
using KSP.Retooled.Patch.Patcher;
using KSP.Retooled.Patch.UnityFS;
using Microsoft.Extensions.Logging;
using Xunit;

namespace KSP.Retooled.Patch.Tests;

/// <summary>
/// Patches between installs whose content is in UnityFS bundles. The build
/// changes squadcore.ksp, ships kspedia.ksp unchanged, and adds an uncompressed
/// bundle.
/// </summary>
public sealed class BundleSourceTests : IDisposable
{
    private const string SQUADCORE = "GameData/Squad/squadcore.ksp";
    private const string KSPEDIA = "GameData/Squad/kspedia.ksp";
    private const string FX = "GameData/Squad/fx.ksp";
    private const string LOOSE = "GameData/Retooled/loose.bin";
    private const string RAW = "GameData/Retooled/raw.bundle";
    private const string PATCH = "retooled-windows.rtpatch";

    private readonly byte[] payload, resources, effects;
    private readonly string root = Path.Combine(Path.GetTempPath(), "retooled-bundles-" + Guid.NewGuid().ToString("N"));

    public BundleSourceTests()
    {
        Random rng = new(7);

        byte[] Bytes(int n)
        {
            byte[] b = new byte[n];
            rng.NextBytes(b);
            return b;
        }

        // The data is compressible, as real assets are. Random bytes don't
        // compress, so a bundle would store them unchanged, and the builder
        // would then copy from the bundle file instead of from the entries.
        byte[] Compressible(int n)
        {
            byte[] b = new byte[n];
            for (int i = 0; i < n; i += 64)
            {
                byte[] run = Bytes(16);
                for (int j = i; j < Math.Min(n, i + 64); j++)
                {
                    b[j] = run[(j - i) % 16];
                }
            }

            return b;
        }

        this.payload   = Compressible(300_000);
        this.resources = Compressible(200_000);
        this.effects   = Compressible(100_000);
        byte[] pedia = Compressible(20_000);
        (string Store, string Install)[] stores = [("Steam", this.Steam), ("GOG", this.Gog)];
        foreach ((string store, string install) in stores)
        {
            // Stock KSP stores bundle data as LZMA. kspedia.ksp uses LZ4 to
            // cover the other compression.
            WriteBundle(
                Path.Combine(install, SQUADCORE),
                AssetBundleCompressionType.LZMA,
                ("CAB-1", this.payload),
                ("CAB-1.resS", this.resources));
            WriteBundle(
                Path.Combine(install, KSPEDIA),
                AssetBundleCompressionType.LZ4,
                ("CAB-4", pedia));
            WriteBundle(
                Path.Combine(install, FX),
                AssetBundleCompressionType.LZMA,
                ("CAB-2", this.effects));

            string buildId = $"build id = 03190\ndistribution name = {store}\n";
            Write(install, "buildID64.txt", System.Text.Encoding.ASCII.GetBytes(buildId));
        }

        byte[] edited = (byte[])this.payload.Clone();
        edited[1234] ^= 0xFF;
        byte[] editedWithInsert =
        [
            ..edited.AsSpan(0, 100_000),
            ..Compressible(5000),
            ..edited.AsSpan(100_000)
        ];

        WriteBundle(
            Path.Combine(this.Build, SQUADCORE),
            AssetBundleCompressionType.LZMA,
            ("CAB-1", editedWithInsert),
            ("CAB-1.resS", this.resources),
            ("CAB-5", Compressible(3000)));
        File.Copy(Path.Combine(this.Steam, KSPEDIA), Path.Combine(this.Build, KSPEDIA));
        WriteBundle(
            Path.Combine(this.Build, RAW),
            AssetBundleCompressionType.None,
            ("CAB-3", this.resources));
        Write(this.Build, LOOSE,
        [
            ..this.resources.AsSpan(0, 150_000),
            ..Bytes(5000),
            ..this.payload
        ]);
        Write(this.Build, "GameData/Retooled/fx.bin", this.effects);
        Write(this.Build, "buildID64.txt", [.."build id = retooled\n"u8]);

        BuildPatch(PATCH, this.Steam, this.Gog);
    }

    private string Steam => Path.Combine(this.root, "steam");
    private string Gog => Path.Combine(this.root, "gog");
    private string Build => Path.Combine(this.root, "build");
    private string PatchPath => Path.Combine(this.root, PATCH);

    public void Dispose()
    {
        if (Directory.Exists(this.root))
        {
            Directory.Delete(this.root, true);
        }
    }

    /// <summary>
    /// Builds a patch named <paramref name="name"/> from the build and the
    /// given source installs, and returns its path.
    /// </summary>
    private string BuildPatch(string name, params string[] sources)
    {
        string patch = Path.Combine(this.root, name);
        PatchBuilder.Build(new BuildOptions
        {
            Sources  = [..sources.Select(s => new BuildSource { Roots = [s] })],
            Target   = this.Build,
            Output   = patch,
            Level    = 3,
            Jobs     = 2,
            Platform = Platform.WINDOWS
        });

        return patch;
    }

    private static void Write(string dir, string relative, byte[] bytes)
    {
        string path = Path.Combine(dir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    private static void WriteBundle(
        string path,
        AssetBundleCompressionType compression,
        params (string Name, byte[] Bytes)[] entries)
    {
        AssetBundleFile bundle = new()
        {
            Header = new AssetBundleHeader
            {
                Signature         = "UnityFS",
                Version           = 7,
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
                    ..entries.Select(e =>
                    {
                        AssetBundleDirectoryInfo info =
                            AssetBundleDirectoryInfo.Create(e.Name, false);
                        info.SetNewData(e.Bytes);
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

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using FileStream file = File.Create(path);
        // Passing false puts the bundle's directory right after the header,
        // which is where Unity puts it.
        written.Pack(new AssetsFileWriter(file), compression, false);
    }

    private static Dictionary<string, string> Tree(string dir) =>
        Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                 .Select(f => Path.GetRelativePath(dir, f).Replace('\\', '/'))
                 .Where(f => !f.StartsWith(
                            InstallJournal.DIRECTORY + "/", StringComparison.Ordinal))
                 .ToDictionary(
                     f => f,
                     f => PatchApplier.Sha256Hex(Path.Combine(dir, f)),
                     StringComparer.OrdinalIgnoreCase);

    private static List<KeyValuePair<string, string>> Sorted(Dictionary<string, string> tree) =>
        [..tree.OrderBy(p => p.Key, StringComparer.Ordinal)];

    private static List<(string Name, string Sha256)> Entries(string bundle)
    {
        using BundleFile unity = BundleFile.Open(bundle)!;
        Dictionary<string, MemoryStream> bytes =
            unity.Entries.ToDictionary(e => e.Name, _ => new MemoryStream());
        unity.Extract(bytes.ToDictionary(b => b.Key, Stream (b) => b.Value));
        return
        [
            ..bytes.Select(b =>
            {
                string hash = Convert.ToHexStringLower(SHA256.HashData(b.Value.ToArray()));
                return (b.Key, hash);
            })
        ];
    }

    /// <summary>
    /// Checks that the install has the same files as the build.
    /// </summary>
    private void AssertMatchesBuild(string install, string? patch = null)
    {
        Dictionary<string, string> expected = Tree(this.Build);
        Dictionary<string, string> actual = Tree(install);
        Assert.Equal(
            expected.Keys.Order(StringComparer.Ordinal),
            actual.Keys.Order(StringComparer.Ordinal));

        HashSet<string> rebuilt =
        [
            ..PatchFile.Open(patch ?? this.PatchPath).Manifest.Outputs
                       .Where(o => o.Bundle is not null)
                       .Select(o => o.Path)
        ];

        foreach ((string path, string hash) in expected)
        {
            // A rebuilt bundle's bytes differ from the build's, so only its
            // entries are compared.
            if (rebuilt.Contains(path))
            {
                Assert.Equal(
                    Entries(Path.Combine(this.Build, path)),
                    Entries(Path.Combine(install, path)));
            }
            else
            {
                Assert.Equal(hash, actual[path]);
            }
        }
    }

    private PatchApplier Applier(string install, string? patch = null) =>
        new(PatchFile.Open(patch ?? this.PatchPath), install);

    private static OutputFile Output(PatchManifest m, string path) =>
        m.Outputs.Single(o => o.Path == path);

    private static string SourcePath(PatchManifest m, int? index) =>
        m.Sources[index!.Value].Path;

    [Fact]
    public void BundleEntriesAreSources()
    {
        PatchManifest m = PatchFile.Open(this.PatchPath).Manifest;

        Assert.Equal(4, m.Version);
        Assert.Contains(
            m.Sources,
            s => s.Path is $"{SQUADCORE}/CAB-1" && s.Size == this.payload.Length);
        Assert.Contains(
            m.Sources,
            s => s.Path is $"{SQUADCORE}/CAB-1.resS" && s.Size == this.resources.Length);
        Assert.Contains(m.Sources, s => s.Path is $"{FX}/CAB-2");
        Assert.Equal([FX], m.Components.SelectMany(c => c.Remove));
    }

    [Fact]
    public void OutputsReadTheUncompressedEntries()
    {
        PatchManifest m = PatchFile.Open(this.PatchPath).Manifest;

        Recipe fx = Assert.Single(Output(m, "GameData/Retooled/fx.bin").Recipes);
        Assert.Equal($"{FX}/CAB-2", SourcePath(m, fx.Same));

        Recipe loose = Assert.Single(Output(m, LOOSE).Recipes);
        List<Segment> copies = [..loose.Segments!.Where(s => s.Kind == SegmentKind.COPY)];
        Assert.Equal(450_000, copies.Sum(s => s.Length));
        Assert.Equal(
            [$"{SQUADCORE}/CAB-1", $"{SQUADCORE}/CAB-1.resS"],
            copies.Select(s => SourcePath(m, s.File)).Distinct().Order());
    }

    [Fact]
    public void AChangedCompressedBundleIsRebuiltFromItsEntries()
    {
        PatchManifest m = PatchFile.Open(this.PatchPath).Manifest;

        OutputFile squadcore = Output(m, SQUADCORE);
        Assert.Null(squadcore.Sha256);
        Assert.Empty(squadcore.Recipes);
        Assert.Equal(BundleCompression.LZMA, squadcore.Bundle!.Compression);
        Assert.Equal("2019.4.18f1", squadcore.Bundle.EngineVersion);
        Assert.Equal(["CAB-1", "CAB-1.resS", "CAB-5"], squadcore.Bundle.Entries.Select(e => e.Name));

        Recipe currentResources = Assert.Single(Output(m, $"{SQUADCORE}/CAB-1.resS").Recipes);
        Assert.Equal($"{SQUADCORE}/CAB-1.resS", SourcePath(m, currentResources.Same));

        Recipe currentPayload = Assert.Single(Output(m, $"{SQUADCORE}/CAB-1").Recipes);
        Assert.Contains(currentPayload.Segments!, s => s.Kind == SegmentKind.COPY && SourcePath(m, s.File) is $"{SQUADCORE}/CAB-1");
        Assert.NotNull(Output(m, $"{SQUADCORE}/CAB-1").Sha256);
    }

    [Fact]
    public void UnchangedAndUncompressedBundlesStayFiles()
    {
        PatchManifest m = PatchFile.Open(this.PatchPath).Manifest;

        Assert.Null(Output(m, KSPEDIA).Bundle);
        Recipe kspedia = Assert.Single(Output(m, KSPEDIA).Recipes);
        Assert.Equal(KSPEDIA, SourcePath(m, kspedia.Same));
        Assert.DoesNotContain(
            m.Outputs,
            o => o.Path.StartsWith(KSPEDIA + "/", StringComparison.Ordinal));

        Assert.Null(Output(m, RAW).Bundle);
        Assert.NotNull(Output(m, RAW).Sha256);
        Assert.DoesNotContain(
            m.Outputs,
            o => o.Path.StartsWith(RAW + "/", StringComparison.Ordinal));
    }

    [Theory, InlineData("steam"), InlineData("gog")]
    public void ASideBySideApplyReproducesTheBuild(string source)
    {
        string output = Path.Combine(this.root, "out");

        Applier(Path.Combine(this.root, source))
            .Apply(new ApplyOptions { OutputDirectory = output });

        AssertMatchesBuild(output);
        using BundleFile rebuilt = BundleFile.Open(Path.Combine(output, SQUADCORE))!;
        Assert.Equal(BundleCompression.LZMA, rebuilt.Layout!.Compression);
    }

    [Fact]
    public void AnInPlaceApplyRebuildsTheBundleItReadsAndReverts()
    {
        Dictionary<string, string> stock = Tree(this.Gog);

        Applier(this.Gog).Apply(new ApplyOptions());

        AssertMatchesBuild(this.Gog);
        InstallJournal journal = InstallJournal.Load(this.Gog)!;
        Assert.Null(journal.Files.Single(f => f.Path is SQUADCORE).Retooled);

        PatchReverter.Revert(this.Gog);
        Assert.Equal(Sorted(stock), Sorted(Tree(this.Gog)));
    }

    [Fact]
    public void AFileAtTheSamePathAsAStockBundleEntryIsRejected()
    {
        File.Delete(Path.Combine(this.Build, KSPEDIA));
        Write(this.Build, $"{KSPEDIA}/CAB-4", [1, 2, 3]);

        BuildOptions options = new()
        {
            Sources  = [new BuildSource { Roots = [this.Steam] }],
            Target   = this.Build,
            Output   = Path.Combine(this.root, "clash.rtpatch"),
            Platform = Platform.WINDOWS
        };

        PatchException error = Assert.Throws<PatchException>(() => PatchBuilder.Build(options));

        Assert.Contains($"{KSPEDIA}/CAB-4", error.Message);
    }

    [Fact]
    public void AChangedBundleEntryIsReported()
    {
        byte[] changed = (byte[])this.payload.Clone();
        changed[0] ^= 1;
        WriteBundle(
            Path.Combine(this.Gog, SQUADCORE),
            AssetBundleCompressionType.LZ4,
            ("CAB-1", changed),
            ("CAB-1.resS", this.resources));
        File.Delete(Path.Combine(this.Gog, FX));

        InstallCheck check = Applier(this.Gog).Check();

        Assert.Equal([$"missing  {FX}/CAB-2", $"modified {SQUADCORE}/CAB-1"], check.Problems);
    }

    [Fact]
    public void AChangedLz4BundleIsRebuiltWithLz4()
    {
        WriteBundle(
            Path.Combine(this.Build, KSPEDIA),
            AssetBundleCompressionType.LZ4,
            ("CAB-4", [..this.effects.AsSpan(0, 20_000)]));
        string patch = BuildPatch("lz4.rtpatch", this.Steam);
        string output = Path.Combine(this.root, "out");

        Applier(this.Steam, patch).Apply(new ApplyOptions { OutputDirectory = output });

        Assert.NotNull(Output(PatchFile.Open(patch).Manifest, KSPEDIA).Bundle);
        AssertMatchesBuild(output, patch);
        using BundleFile rebuilt = BundleFile.Open(Path.Combine(output, KSPEDIA))!;
        Assert.Equal(BundleCompression.LZ4_HC, rebuilt.Layout!.Compression);
    }

    [Fact]
    public void ABundleWithDuplicateEntryNamesStaysAFile()
    {
        const string DUPES = "GameData/Retooled/dupes.ksp";
        WriteBundle(Path.Combine(this.Build, DUPES),
                    AssetBundleCompressionType.LZMA,
                    ("CAB-9", this.payload),
                    ("CAB-9", this.resources));
        string patch = BuildPatch("dupes.rtpatch", this.Steam);

        PatchManifest m = PatchFile.Open(patch).Manifest;

        Assert.Null(Output(m, DUPES).Bundle);
        Assert.NotNull(Output(m, DUPES).Sha256);
        Assert.DoesNotContain(m.Outputs, o => o.Path.StartsWith(DUPES + "/", StringComparison.Ordinal));
    }

    [Fact]
    public void ATruncatedBundleIsAnOrdinaryFile()
    {
        const string BROKEN = "GameData/Squad/broken.ksp";
        byte[] truncated = [.."UnityFS\0"u8, 0, 0];
        Write(this.Steam, BROKEN, truncated);
        Write(this.Build, BROKEN, truncated);
        string patch = BuildPatch("truncated.rtpatch", this.Steam);
        string output = Path.Combine(this.root, "out");

        Applier(this.Steam, patch).Apply(new ApplyOptions { OutputDirectory = output });

        PatchManifest m = PatchFile.Open(patch).Manifest;
        Assert.Contains(m.Sources, s => s.Path is BROKEN);
        Assert.DoesNotContain(
            m.Sources,
            s => s.Path.StartsWith(BROKEN + "/", StringComparison.Ordinal));
        AssertMatchesBuild(output, patch);
    }

    [Fact]
    public void ATruncatedStockBundleIsReportedAsModified()
    {
        Write(this.Gog, SQUADCORE, [.."UnityFS\0"u8, 0, 0]);

        InstallCheck check = Applier(this.Gog).Check();

        Assert.Contains($"modified {SQUADCORE}/CAB-1", check.Problems);
    }

    [Fact]
    public void ABundleWithAnUncompressedFirstBlockIsRead()
    {
        // This packs into a raw 128 KB block, because random bytes don't
        // compress, and a short compressed last block. AssetsTools.NET looks
        // for a block that doesn't exist when it reads past the first.
        const string MIXED = "GameData/Squad/mixed.ksp";
        byte[] random = new byte[128 << 10];
        new Random(3).NextBytes(random);
        byte[] content = [..random, ..new byte[64 << 10]];
        WriteBundle(
            Path.Combine(this.Steam, MIXED),
            AssetBundleCompressionType.LZ4,
            ("CAB-7", content));
        File.Copy(Path.Combine(this.Steam, MIXED), Path.Combine(this.Build, MIXED));

        PatchManifest m = PatchFile.Open(BuildPatch("mixed.rtpatch", this.Steam)).Manifest;

        string hash = Convert.ToHexStringLower(SHA256.HashData(content));
        Assert.Contains(m.Sources, s => s.Path is $"{MIXED}/CAB-7" && s.Sha256 == hash);
    }

    [Fact]
    public void AFailedBuildDeletesItsSpool()
    {
        // The build lacks this top-level file, so the build is rejected after
        // the source's bundles are extracted.
        Write(this.Steam, "extra.txt", [1]);

        Assert.Throws<PatchException>(() => BuildPatch("failed.rtpatch", this.Steam));

        Assert.False(Directory.Exists(Path.Combine(this.root, "failed.rtpatch.spool")));
    }

    [Fact]
    public void CancellingWhileBundlesAreRebuiltLeavesTheInstallAlone()
    {
        Dictionary<string, string> stock = Tree(this.Gog);
        using CancellationTokenSource cancel = new();

        // WriteOutputs logs this line after it has rebuilt the last bundle,
        // which is the last moment before the commit.
        CallbackLogger logger = new(line =>
        {
            if (line.Contains("bundles rebuilt", StringComparison.OrdinalIgnoreCase))
            {
                // ReSharper disable once AccessToDisposedClosure
                cancel.Cancel();
            }
        });

        ApplyOptions options = new() { Logger = logger, Cancellation = cancel.Token };

        Assert.ThrowsAny<OperationCanceledException>(() => Applier(this.Gog).Apply(options));
        Assert.False(InstallJournal.Exists(this.Gog));
        Assert.Equal(Sorted(stock), Sorted(Tree(this.Gog)));
    }

    /// <summary>
    /// A logger that calls <paramref name="onLog"/> with each line written to it.
    /// </summary>
    private sealed class CallbackLogger(Action<string> onLog) : ILogger
    {
        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            string message = formatter(state, exception);
            Console.WriteLine($"[{logLevel}]: {message}");
            onLog(message);
        }
    }
}
