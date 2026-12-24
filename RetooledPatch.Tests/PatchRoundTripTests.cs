using System.Text;
using KSP.Retooled.Launcher.Common;
using KSP.Retooled.Patch.Cli;
using KSP.Retooled.Patch.Exceptions;
using KSP.Retooled.Patch.Install;
using KSP.Retooled.Patch.IO;
using KSP.Retooled.Patch.Models.Journal;
using KSP.Retooled.Patch.Models.Manifest;
using KSP.Retooled.Patch.Patcher;
using KSP.Retooled.Patch.Utils;
using Xunit;

namespace KSP.Retooled.Patch.Tests;

/// <summary>
/// Two store variants of one stock install (Steam and GOG: different player data, executable and store DLL) patched
/// into one build that ships Steam's DLL.
/// </summary>
public sealed class PatchRoundTripTests : IDisposable
{
    private const string UNCHANGED_FILE = "saves/scenarios/Mun Orbit.sfs";

    private readonly Dictionary<string, string> gogTree;
    private readonly string root = Path.Combine(Path.GetTempPath(), "retooled-patch-" + Guid.NewGuid().ToString("N"));

    public PatchRoundTripTests()
    {
        Random rng = new(42);

        byte[] Bytes(int n)
        {
            byte[] b = new byte[n];
            rng.NextBytes(b);
            return b;
        }

        void Both(string relative, byte[] bytes)
        {
            Write(this.Steam, relative, bytes);
            Write(this.Gog, relative, bytes);
        }

        byte[] shared = Bytes(50_000), data = Bytes(300_000), dlc = Bytes(20_000), steamDll = Bytes(3000);
        Both("GameData/Squad/same.cfg", shared);
        Write(this.Steam, "KSP_x64_Data/level0", data);
        byte[] gogData = (byte[])data.Clone();
        gogData[100_000] ^= 0xFF;
        Write(this.Gog, "KSP_x64_Data/level0", gogData);
        Both("KSP_x64_Data/gone.assets", Bytes(1000));
        Write(this.Steam, "KSP_x64.exe", Bytes(4000));
        Write(this.Gog, "KSP_x64.exe", Bytes(4100));
        Write(this.Steam, "KSP_x64_Data/Plugins/x86_64/steam_api64.dll", steamDll);
        Write(this.Gog, "KSP_x64_Data/Plugins/x86_64/galaxy64.dll", Bytes(2000));
        Write(this.Steam, "buildID64.txt", [.."build id = 03190\ndistribution name = Steam\n"u8]);
        Write(this.Gog, "buildID64.txt", [.."build id = 03190\ndistribution name = GOG\nlanguage = ja\n"u8]);
        Both("GameData/SquadExpansion/Serenity/dlc.bin", dlc);
        Both("saves/default/persistent.sfs", Bytes(100));
        byte[] scenario = Bytes(300);
        Both("saves/scenarios/Mun Orbit.sfs", scenario);
        Write(this.Build, "saves/scenarios/Mun Orbit.sfs", scenario);
        Directory.CreateDirectory(Path.Combine(this.Steam, "Missions"));
        Directory.CreateDirectory(Path.Combine(this.Gog, "Missions"));
        Directory.CreateDirectory(Path.Combine(this.Build, "Missions"));

        Write(this.Build, "GameData/Squad/same.cfg", shared);
        byte[] edited = (byte[])data.Clone();
        edited[1234] ^= 0xFF;
        Write(this.Build, "KSP_x64_Data/level0", edited);
        Write(this.Build, "KSP_x64_Data/moved.cfg", shared);
        Write(this.Build, "KSP_x64.exe", Bytes(4000));
        Write(this.Build, "KSP_x64_Data/Plugins/x86_64/steam_api64.dll", steamDll);
        Write(this.Build, "buildID64.txt", [.."build id = retooled\n"u8]);
        Write(this.Build, "GameData/Retooled/new.dll", Bytes(10_000));
        byte[] dlcEdited = (byte[])dlc.Clone();
        dlcEdited[0] ^= 1;
        Write(this.Build, "GameData/SquadExpansion/Serenity/dlc.bin", dlcEdited);
        Write(this.Build, "KSP_BackUpThisFolder_ButDontShipItWithYourGame/x.pdb", Bytes(10));
        Write(this.Build, "KSP_x64_Data/Plugins/x86_64/lib_burst_generated.pdb", Bytes(2000));

        // payloads relocated between files, as Unity does with .resS data; GOG's second payload differs
        byte[] payloadA = Bytes(400_000), payloadB = Bytes(400_000);
        Both("KSP_x64_Data/sharedassets1.assets.resS", payloadA);
        Write(this.Steam, "KSP_x64_Data/sharedassets2.assets.resS", payloadB);
        Write(this.Gog, "KSP_x64_Data/sharedassets2.assets.resS", [..payloadB.AsSpan(0, 200_000), ..Bytes(200_000)]);
        Write(this.Build, "KSP_x64_Data/sharedassets1.assets.resS", [..payloadB.AsSpan(100_000, 250_000), ..Bytes(5000), ..payloadA.AsSpan(0, 300_000)]);

        // a chunk straddling the end of one copy run can match another stock file (C holds A's tail and the new data)
        byte[] tail = Bytes(150_000);
        Both("KSP_x64_Data/sharedassets3.assets.resS", [..payloadA.AsSpan(200_000, 100_000), ..tail]);
        Write(this.Build, "KSP_x64_Data/sharedassets3.assets.resS", [..payloadA.AsSpan(0, 300_000), ..tail]);

        // Finder and Explorer write these wherever a folder was browsed: neither stock files nor shipped
        Write(this.Steam, ".DS_Store", [.."Bud1 steam"u8]);
        Write(this.Gog, "GameData/.DS_Store", [.."Bud1 gog"u8]);
        Write(this.Build, ".DS_Store", [.."Bud1 build"u8]);
        Write(this.Build, "GameData/Squad/Thumbs.db", [.."thumbs"u8]);
        Write(this.Build, "GameData/desktop.ini", [.."[.ShellClassInfo]"u8]);

        this.gogTree = Tree(this.Gog);
        PatchBuilder.Build(Options(this.PatchPath));
    }

    private string Steam => Path.Combine(this.root, "steam");
    private string Gog => Path.Combine(this.root, "gog");
    private string Build => Path.Combine(this.root, "build");
    private string PatchPath => Path.Combine(this.root, "retooled-windows.rtpatch");

    public void Dispose()
    {
        if (Directory.Exists(this.root)) Directory.Delete(this.root, true);
    }

    private BuildOptions Options(string output) => new()
    {
        Sources = [new BuildSource { Roots = [this.Steam] }, new BuildSource { Roots = [this.Gog] }],
        Target  = this.Build,
        Output  = output,
        Level   = 3,
        Jobs    = 2
    };

    private static void Write(string dir, string relative, byte[] bytes)
    {
        string path = Path.Combine(dir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    private static Dictionary<string, string> Tree(string dir) => Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                                                                           .ToDictionary(f => Path.GetRelativePath(dir, f).Replace('\\', '/'), PatchApplier.Sha256Hex, StringComparer.OrdinalIgnoreCase);

    private static List<string> Directories(string dir) =>
    [
        ..Directory.EnumerateDirectories(dir, "*", SearchOption.AllDirectories)
                   .Select(d => Path.GetRelativePath(dir, d).Replace('\\', '/')).Order(StringComparer.Ordinal)
    ];

    private Dictionary<string, string> Shipped()
    {
        Dictionary<string, string> tree = Tree(this.Build);
        foreach (string excluded in new[] { "KSP_BackUpThisFolder_ButDontShipItWithYourGame/x.pdb", ".DS_Store", "GameData/Squad/Thumbs.db", "GameData/desktop.ini" })
        {
            tree.Remove(excluded);
        }

        return tree;
    }

    private PatchApplier Applier(string install) => new(PatchFile.Open(this.PatchPath), install);

    [Theory, InlineData("steam"), InlineData("gog")]
    public void EverySourceReproducesTheBuild(string source)
    {
        string output = Path.Combine(this.root, "out");
        InstallCheck check = Applier(Path.Combine(this.root, source)).Apply(new ApplyOptions { OutputDirectory = output });
        Assert.Equal(source + "-03190", check.Variant);
        Assert.Equal(Shipped().OrderBy(p => p.Key, StringComparer.Ordinal), Tree(output).OrderBy(p => p.Key, StringComparer.Ordinal));
        Assert.True(Directory.Exists(Path.Combine(output, "Missions")));
    }

    [Fact]
    public void ABuildIdenticalToItsSourceHasNothingToDiff()
    {
        string patch = Path.Combine(this.root, "unchanged.rtpatch");

        PatchBuilder.Build(new BuildOptions
        {
            Sources = [new BuildSource { Roots = [this.Steam] }],
            Target  = this.Steam,
            Output  = patch,
            Level   = 3,
            Jobs    = 2
        });

        Assert.All(PatchFile.Open(patch).Manifest.Outputs, o => Assert.NotNull(Assert.Single(o.Recipes).Same));
    }

    [Fact]
    public void SecondSourceOnlyAddsWhatItCannotReuse()
    {
        PatchManifest m = PatchFile.Open(this.PatchPath).Manifest;
        Assert.Equal(["steam-03190", "gog-03190"], m.Variants.Select(v => v.Id));
        Assert.Equal(["serenity", "core"], m.Sections.Select(s => s.Name));
        // the executable and buildID are literals, which read no stock file, so GOG reuses them
        List<string> withAlternatives = [..m.Outputs.Where(o => o.Recipes.Count > 1).Select(o => o.Path).Order(StringComparer.Ordinal)];
        Assert.Equal(["KSP_x64_Data/Plugins/x86_64/steam_api64.dll", "KSP_x64_Data/level0", "KSP_x64_Data/sharedassets1.assets.resS"],
                     withAlternatives);

        Assert.Equal(["KSP_x64_Data/gone.assets", "KSP_x64_Data/Plugins/x86_64/galaxy64.dll", "KSP_x64_Data/sharedassets2.assets.resS"],
                     m.Components.Single(c => c.Name is "core").Remove);
    }

    /// <summary>
    /// Two sources whose stock files differ outside the bytes that the build changes have recipes with the same blobs,
    /// and the patch stores those once.
    /// </summary>
    [Fact]
    public void RecipesWithTheSameBlobsShareThem()
    {
        const string PATH = "KSP_x64_Data/shared.assets";
        byte[] literal = AddSharedOutput(PATH);
        string patch = Path.Combine(this.root, "shared.rtpatch");
        BuildResult built = PatchBuilder.Build(Options(patch));

        PatchManifest m = PatchFile.Open(patch).Manifest;
        List<Recipe> recipes = m.Outputs.Single(o => o.Path is PATH).Recipes;
        Assert.Equal(2, recipes.Count);
        Assert.NotEqual(recipes[0].Inputs(), recipes[1].Inputs());
        Assert.True(recipes[0].ArchiveBytes >= literal.Length);
        Assert.Equal((recipes[0].Section, recipes[0].Offset, recipes[0].ArchiveBytes),
                     (recipes[1].Section, recipes[1].Offset, recipes[1].ArchiveBytes));
        Assert.Contains("shared with an earlier source", built.Report);

        long stored = m.Outputs.SelectMany(o => o.Recipes)
                       .Where(r => r.Section is not null)
                       .DistinctBy(r => (r.Section, r.Offset))
                       .Sum(r => r.ArchiveBytes);
        Assert.Equal(stored, m.Sections.Sum(s => s.Size));

        foreach (string source in new[] { this.Steam, this.Gog })
        {
            string output = Path.Combine(this.root, "out-" + Path.GetFileName(source));
            new PatchApplier(PatchFile.Open(patch), source).Apply(new ApplyOptions { OutputDirectory = output });
            Assert.Equal(Shipped().OrderBy(p => p.Key, StringComparer.Ordinal), Tree(output).OrderBy(p => p.Key, StringComparer.Ordinal));
        }
    }

    /// <summary>
    /// Adds a file that the build makes by appending new bytes to a stock payload. Both sources have the payload, but
    /// each has it in a file with different bytes after it.
    /// </summary>
    private byte[] AddSharedOutput(string path)
    {
        Random rng = new(7);
        byte[] payload = new byte[300_000], literal = new byte[100_000];
        rng.NextBytes(payload);
        rng.NextBytes(literal);
        foreach (string source in new[] { this.Steam, this.Gog })
        {
            byte[] own = new byte[50_000];
            rng.NextBytes(own);
            Write(source, path, [..payload, ..own]);
        }

        Write(this.Build, path, [..payload, ..literal]);
        return literal;
    }

    /// <summary>
    /// The recipes of one output are next to each other in the section, in the order that an apply reads the outputs.
    /// </summary>
    [Fact]
    public void ASectionHasItsBlobsInOutputOrder()
    {
        PatchManifest m = PatchFile.Open(this.PatchPath).Manifest;
        foreach (IGrouping<int?, Recipe> section in m.Outputs.SelectMany(o => o.Recipes)
                                                     .Where(r => r.Section is not null)
                                                     .GroupBy(r => r.Section))
        {
            Assert.Equal(section.Select(r => r.Offset).Order(), section.Select(r => r.Offset));
        }
    }

    [Theory]
    [InlineData(27, 0, 27)]
    [InlineData(27, 1L << 27, 27)]
    [InlineData(27, (1L << 27) + 1, 28)]
    [InlineData(27, 280L << 20, 29)]
    [InlineData(27, 1L << 29, 29)]
    [InlineData(27, (1L << 29) + 1, 27)]
    [InlineData(31, 280L << 20, 31)]
    public void TheWindowGrowsToReachASimilarBlob(int window, long distance, int expected) =>
        Assert.Equal(expected, PatchBuilder.WindowFor(window, [1000, distance]));

    [Fact]
    public void AWindowThatNoBlobNeedsStaysTheSame() => Assert.Equal(27, PatchBuilder.WindowFor(27, []));

    [Fact]
    public void RelocatedStockBytesBecomeCopies()
    {
        PatchManifest m = PatchFile.Open(this.PatchPath).Manifest;
        OutputFile output = m.Outputs.Single(o => o.Path is "KSP_x64_Data/sharedassets1.assets.resS");
        List<Segment> copies = [..output.Recipes[0].Segments!.Where(s => s.Kind == SegmentKind.COPY)];
        Assert.Equal(550_000, copies.Sum(s => s.Length));
        Assert.Equal(["KSP_x64_Data/sharedassets1.assets.resS", "KSP_x64_Data/sharedassets2.assets.resS"],
                     copies.Select(s => m.Sources[s.File!.Value].Path).Distinct().Order());
    }

    /// <summary>
    /// Copies are found the same way when the copy matcher reads files through
    /// small spans.
    /// </summary>
    // The matcher reads stock and target files through spans of at most a
    // window, because a file can be over 2 GB. A small window puts span
    // boundaries inside both payloads that sharedassets1 copies, on both the
    // stock and the target side.
    [Fact]
    public void CopiesCrossCopyMatchWindows()
    {
        string patch = Path.Combine(this.root, "windowed.rtpatch");
        PatchBuilder.Build(new BuildOptions
        {
            Sources         = [new BuildSource { Roots = [this.Steam] }],
            Target          = this.Build,
            Output          = patch,
            Level           = 3,
            Jobs            = 2,
            CopyMatchWindow = 100_000
        });

        PatchManifest m = PatchFile.Open(patch).Manifest;
        OutputFile output = m.Outputs.Single(o => o.Path is "KSP_x64_Data/sharedassets1.assets.resS");
        Assert.Equal(550_000, output.Recipes[0].Segments!.Where(s => s.Kind == SegmentKind.COPY).Sum(s => s.Length));

        string applied = Path.Combine(this.root, "windowed-out");
        new PatchApplier(PatchFile.Open(patch), this.Steam).Apply(new ApplyOptions { OutputDirectory = applied });
        Assert.Equal(Shipped().OrderBy(p => p.Key, StringComparer.Ordinal), Tree(applied).OrderBy(p => p.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void MixedInstallStillApplies()
    {
        File.Copy(Path.Combine(this.Gog, "KSP_x64_Data/level0"), Path.Combine(this.Steam, "KSP_x64_Data/level0"), true);
        string output = Path.Combine(this.root, "out");
        InstallCheck check = Applier(this.Steam).Apply(new ApplyOptions { OutputDirectory = output });
        Assert.Null(check.Variant);
        Assert.Equal(Shipped().OrderBy(p => p.Key, StringComparer.Ordinal), Tree(output).OrderBy(p => p.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void InPlaceThenRevertRestoresTheStockInstall()
    {
        List<string> directories = Directories(this.Gog);
        Applier(this.Gog).Apply(new ApplyOptions());
        Dictionary<string, string> tree = Tree(this.Gog);
        foreach ((string path, string hash) in Shipped())
        {
            Assert.Equal(hash, tree[path]);
        }

        Assert.False(tree.ContainsKey("KSP_x64_Data/gone.assets"));
        Assert.False(tree.ContainsKey("KSP_x64_Data/Plugins/x86_64/galaxy64.dll"));
        Assert.True(tree.ContainsKey("saves/default/persistent.sfs"));
        Assert.True(tree.ContainsKey("GameData/.DS_Store"));
        Assert.True(Directory.Exists(Path.Combine(this.Gog, "Missions")));
        Assert.False(Directory.Exists(Path.Combine(this.Gog, InstallJournal.STAGING_DIRECTORY)));
        Assert.True(InstallJournal.Exists(this.Gog));

        // the game runs: a new save, a changed save and the texture cache
        Write(this.Gog, "saves/career/persistent.sfs", [1, 2, 3]);
        Write(this.Gog, "saves/default/persistent.sfs", [4, 5, 6]);
        Write(this.Gog, "PluginData/TextureCache/abc.bin", [7]);

        PatchReverter.Revert(this.Gog);
        Dictionary<string, string> expected = new(this.gogTree, StringComparer.OrdinalIgnoreCase)
        {
            ["saves/career/persistent.sfs"] = Tree(this.Gog)["saves/career/persistent.sfs"],
            ["saves/default/persistent.sfs"] = Tree(this.Gog)["saves/default/persistent.sfs"]
        };

        Assert.Equal(expected.OrderBy(p => p.Key, StringComparer.Ordinal), Tree(this.Gog).OrderBy(p => p.Key, StringComparer.Ordinal));
        Assert.Equal(directories.Append("saves/career").Order(StringComparer.Ordinal), Directories(this.Gog));
        Assert.False(InstallJournal.Exists(this.Gog));
    }

    [Fact]
    public void InPlaceSetsTheStockLanguageInSettings()
    {
        Write(this.Gog, "settings.cfg", [.."SETTINGS_FILE_VERSION = 1.3.0\r\nLANGUAGE = en-us\r\nTUTORIALS_EDITOR_ENABLE = False\r\n"u8]);
        Applier(this.Gog).Apply(new ApplyOptions());
        Assert.Equal("SETTINGS_FILE_VERSION = 1.3.0\r\nLANGUAGE = ja\r\nTUTORIALS_EDITOR_ENABLE = False\r\n",
                     File.ReadAllText(Path.Combine(this.Gog, "settings.cfg")));
    }

    [Fact]
    public void InPlaceReplacesAHardLinkedSettingsFileInsteadOfWritingIntoIt()
    {
        const string STOCK = "LANGUAGE = en-us\n";
        Write(this.root, "shared-settings.cfg", Encoding.UTF8.GetBytes(STOCK));
        Assert.True(FileClone.TryHardLink(Path.Combine(this.root, "shared-settings.cfg"), Path.Combine(this.Gog, "settings.cfg")));

        Applier(this.Gog).Apply(new ApplyOptions());

        Assert.Equal("LANGUAGE = ja\n", File.ReadAllText(Path.Combine(this.Gog, "settings.cfg")));
        Assert.Equal(STOCK, File.ReadAllText(Path.Combine(this.root, "shared-settings.cfg")));
    }

    /// <summary>
    /// Moves the directory at <paramref name="relative"/> outside <paramref name="install"/> and puts a symlink
    /// at its original path. If symlink creation fails, restores the directory and returns false.
    /// </summary>
    private bool ShareDirectory(string install, string relative)
    {
        string inside = Path.Combine(install, relative), outside = Path.Combine(this.root, "shared", relative);
        Directory.CreateDirectory(Path.GetDirectoryName(outside)!);
        Directory.Move(inside, outside);
        try
        {
            Directory.CreateSymbolicLink(inside, outside);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Directory.Move(outside, inside);
            return false;
        }
    }

    [Fact]
    public void InPlaceCopiesASymlinkedDirectoryBeforeChangingIt()
    {
        if (!ShareDirectory(this.Gog, "KSP_x64_Data")) return;

        string shared = Path.Combine(this.root, "shared", "KSP_x64_Data");
        // Verify that the local copy preserves a nested symlink that the patch never traverses.
        Directory.CreateSymbolicLink(Path.Combine(shared, "Linked"), Path.Combine(this.Gog, "Missions"));
        Dictionary<string, string> before = Tree(shared);

        Applier(this.Gog).Apply(new ApplyOptions());

        Assert.Equal(before.OrderBy(p => p.Key, StringComparer.Ordinal), Tree(shared).OrderBy(p => p.Key, StringComparer.Ordinal));
        DirectoryInfo data = new(Path.Combine(this.Gog, "KSP_x64_Data"));
        Assert.Null(data.LinkTarget);
        Assert.NotNull(new DirectoryInfo(Path.Combine(data.FullName, "Linked")).LinkTarget);
        Dictionary<string, string> tree = Tree(this.Gog);
        foreach ((string path, string hash) in Shipped())
        {
            Assert.Equal(hash, tree[path]);
        }

        Assert.False(tree.ContainsKey("KSP_x64_Data/gone.assets"));

        PatchReverter.Revert(this.Gog);
        Assert.Equal(before.OrderBy(p => p.Key, StringComparer.Ordinal), Tree(shared).OrderBy(p => p.Key, StringComparer.Ordinal));
        Assert.Equal(this.gogTree.OrderBy(p => p.Key, StringComparer.Ordinal), Tree(this.Gog).OrderBy(p => p.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void InPlaceLeavesASymlinkedDirectoryItDoesNotTouch()
    {
        Write(this.Gog, "GameData/SomeMod/mod.cfg", [1, 2, 3]);
        if (!ShareDirectory(this.Gog, "GameData/SomeMod")) return;

        Applier(this.Gog).Apply(new ApplyOptions());

        Assert.NotNull(new DirectoryInfo(Path.Combine(this.Gog, "GameData/SomeMod")).LinkTarget);
    }

    [Fact]
    public void PatchedInstallIsRefusedUntilReverted()
    {
        Applier(this.Steam).Apply(new ApplyOptions());
        PatchException error = Assert.Throws<PatchException>(() => Applier(this.Steam).Apply(new ApplyOptions()));
        Assert.Contains("revert", error.Message);
        PatchReverter.Revert(this.Steam);
        Assert.True(Applier(this.Steam).Check().CanApply);
    }

    [Fact]
    public void AnApplyThatFailsAtTheLastStepLeavesTheStockInstall()
    {
        Write(this.Gog, "settings.cfg", [.."LANGUAGE = en-us\n"u8]);
        List<string> directories = Directories(this.Gog);
        Dictionary<string, string> stock = Tree(this.Gog);

        // every move, the settings and the removed directories are done by the time the journal can't be saved
        Assert.ThrowsAny<SystemException>(() => Applier(this.Gog).Apply(new ApplyOptions
        {
            BeforeMove = _ => Directory.CreateDirectory(Path.Combine(this.Gog, InstallJournal.DIRECTORY, "journal.json.tmp"))
        }));

        Assert.Equal(stock.OrderBy(p => p.Key, StringComparer.Ordinal), Tree(this.Gog).OrderBy(p => p.Key, StringComparer.Ordinal));
        Assert.Equal(directories, Directories(this.Gog));
        Assert.True(Applier(this.Gog).Check().CanApply);
    }

    [Fact]
    public void AnApplyBlockedPartWayByTheInstallLeavesTheStockInstall()
    {
        // a directory where the build has a new file, so the move in fails after the stock files have moved out
        Write(this.Gog, "GameData/Retooled/new.dll/mine.txt", [1]);
        Dictionary<string, string> stock = Tree(this.Gog);

        Assert.ThrowsAny<SystemException>(() => Applier(this.Gog).Apply(new ApplyOptions()));

        Assert.Equal(stock.OrderBy(p => p.Key, StringComparer.Ordinal), Tree(this.Gog).OrderBy(p => p.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void AnApplyThatFailsWhileStagingLeavesNoScratch()
    {
        Dictionary<string, string> stock = Tree(this.Gog);
        using CancellationTokenSource cancel = new();
        SyncProgress progress = new(p =>
        {
            // ReSharper disable once AccessToDisposedClosure
            if (p.Stage is "write") cancel.Cancel();
        });

        Assert.Throws<OperationCanceledException>(() =>
                                                      Applier(this.Gog).Apply(new ApplyOptions { Progress = progress, Cancellation = cancel.Token }));

        Assert.Equal(stock.OrderBy(p => p.Key, StringComparer.Ordinal), Tree(this.Gog).OrderBy(p => p.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void AnApplyLeavesNoTransactionFiles()
    {
        Applier(this.Gog).Apply(new ApplyOptions());
        Assert.False(Directory.Exists(Path.Combine(this.Gog, InstallJournal.TRANSACTION_DIRECTORY)));
        Assert.Equal(JournalState.APPLIED, InstallJournal.Load(this.Gog)!.State);
    }

    [Fact]
    public void ARevertFinishesARollbackThatFailed()
    {
        Dictionary<string, string> stock = Tree(this.Gog);
        string staging = Path.Combine(this.Gog, InstallJournal.STAGING_DIRECTORY);
        string? movedIn = null;

        PatchException error = Assert.Throws<PatchException>(() => Applier(this.Gog).Apply(new ApplyOptions
        {
            BeforeMove = path =>
            {
                if (movedIn is not null)
                {
                    // a file where the staged one came from stops the rollback there
                    Write(staging, movedIn, [1]);
                    throw new IOException("disk full");
                }

                string relative = Path.GetRelativePath(this.Gog, path);
                if (!relative.StartsWith(InstallJournal.DIRECTORY, StringComparison.Ordinal)) movedIn = relative;
            }
        }));

        Assert.Contains("disk full", error.Message);
        Assert.Contains("Undoing the install failed", error.Message);
        Assert.Equal(JournalState.COMMITTING, InstallJournal.Load(this.Gog)!.State);
        Assert.False(Applier(this.Gog).Check().CanApply);

        PatchReverter.Revert(this.Gog);
        Assert.Equal(stock.OrderBy(p => p.Key, StringComparer.Ordinal), Tree(this.Gog).OrderBy(p => p.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void RevertUndoesAnInterruptedApply()
    {
        Applier(this.Gog).Apply(new ApplyOptions());
        // as if the apply stopped after backing up level0 but before moving the new file in
        InstallJournal journal = InstallJournal.Load(this.Gog)!;
        journal.State = JournalState.COMMITTING;
        journal.Save(this.Gog);
        File.Delete(Path.Combine(this.Gog, "KSP_x64_Data/level0"));
        File.Delete(Path.Combine(this.Gog, "GameData/Retooled/new.dll"));
        // and before backing up gone.assets
        File.Move(Path.Combine(this.Gog, InstallJournal.ORIGINAL_DIRECTORY, "KSP_x64_Data/gone.assets"), Path.Combine(this.Gog, "KSP_x64_Data/gone.assets"));

        PatchReverter.Revert(this.Gog);
        Assert.Equal(this.gogTree.OrderBy(p => p.Key, StringComparer.Ordinal), Tree(this.Gog).OrderBy(p => p.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void DlcIsSkippedWhenNotInstalled()
    {
        Directory.Delete(Path.Combine(this.Gog, "GameData/SquadExpansion/Serenity"), true);
        string output = Path.Combine(this.root, "out");
        InstallCheck check = Applier(this.Gog).Apply(new ApplyOptions { OutputDirectory = output });
        Assert.Equal(["makinghistory", "serenity"], check.SkippedComponents);
        Dictionary<string, string> expected = Shipped();
        expected.Remove("GameData/SquadExpansion/Serenity/dlc.bin");
        Assert.Equal(expected.OrderBy(p => p.Key, StringComparer.Ordinal), Tree(output).OrderBy(p => p.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void ModifiedInstallIsRejectedBeforeWriting()
    {
        File.WriteAllBytes(Path.Combine(this.Gog, "KSP_x64_Data/level0"), [1, 2, 3]);
        string output = Path.Combine(this.root, "out");
        PatchException error = Assert.Throws<PatchException>(() => Applier(this.Gog).Apply(new ApplyOptions { OutputDirectory = output }));
        Assert.Contains("KSP_x64_Data/level0", error.Message);
        Assert.False(Directory.Exists(output));
    }

    [Fact]
    public void EditedUnchangedFileIsCarriedAcross()
    {
        File.WriteAllBytes(Path.Combine(this.Gog, UNCHANGED_FILE), [1, 2, 3]);
        string output = Path.Combine(this.root, "out");
        InstallCheck check = Applier(this.Gog).Apply(new ApplyOptions { OutputDirectory = output });
        Assert.Equal("gog-03190", check.Variant);
        Dictionary<string, string> expected = Shipped();
        expected[UNCHANGED_FILE] = PatchApplier.Sha256Hex(Path.Combine(this.Gog, UNCHANGED_FILE));
        Assert.Equal(expected.OrderBy(p => p.Key, StringComparer.Ordinal), Tree(output).OrderBy(p => p.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void MissingUnchangedFileStaysMissing()
    {
        File.Delete(Path.Combine(this.Gog, UNCHANGED_FILE));
        string output = Path.Combine(this.root, "out");
        Assert.Equal("gog-03190", Applier(this.Gog).Apply(new ApplyOptions { OutputDirectory = output }).Variant);
        Dictionary<string, string> expected = Shipped();
        expected.Remove(UNCHANGED_FILE);
        Assert.Equal(expected.OrderBy(p => p.Key, StringComparer.Ordinal), Tree(output).OrderBy(p => p.Key, StringComparer.Ordinal));
    }

    [Theory, InlineData(false), InlineData(true)]
    public void InPlaceLeavesUnchangedFilesAlone(bool missing)
    {
        string path = Path.Combine(this.Gog, UNCHANGED_FILE);
        if (missing)
        {
            File.Delete(path);
        }
        else
        {
            File.WriteAllBytes(path, [1, 2, 3]);
        }

        Dictionary<string, string> stock = Tree(this.Gog);

        Applier(this.Gog).Apply(new ApplyOptions());
        Assert.Equal(!missing, File.Exists(path));
        if (!missing) Assert.Equal([1, 2, 3], File.ReadAllBytes(path));
        Assert.DoesNotContain(InstallJournal.Load(this.Gog)!.Files, f => f.Path == UNCHANGED_FILE);

        PatchReverter.Revert(this.Gog);
        Assert.Equal(stock.OrderBy(p => p.Key, StringComparer.Ordinal), Tree(this.Gog).OrderBy(p => p.Key, StringComparer.Ordinal));
    }

    // same.cfg is unchanged, but moved.cfg is a copy of it
    [Theory, InlineData(false), InlineData(true)]
    public void UnchangedFileAnotherOutputReadsIsStillRequired(bool missing)
    {
        string path = Path.Combine(this.Gog, "GameData/Squad/same.cfg");
        if (missing)
        {
            File.Delete(path);
        }
        else
        {
            File.WriteAllBytes(path, [1, 2, 3]);
        }

        IReadOnlyList<string> problems = Applier(this.Gog).Check().Problems;
        Assert.Equal([(missing ? "missing  " : "modified ") + "GameData/Squad/same.cfg"], problems);
    }

    private string BuildWithCopiedPaths()
    {
        Write(this.Steam, "GameData/Squad/part.dds", [1]);
        Write(this.Gog, "GameData/Squad/part.dds", [2]);
        Write(this.Build, "GameData/Squad/part.dds", [1]);
        Write(this.Gog, "GameData/Squad/Mod/mod.cfg", [3]);
        Directory.CreateDirectory(Path.Combine(this.Gog, "GameData/Squad/Empty"));
        Write(this.Steam, "Plugins/store.dll", [4]);
        Write(this.Gog, "Plugins/store.dll", [4]);
        Write(this.Steam, "EULA.txt", [5]);
        Write(this.Gog, "EULA.txt", [6]);
        Write(this.Build, "EULA.txt", [7]);
        string patch = Path.Combine(this.root, "copied.rtpatch");
        PatchBuilder.Build(new BuildOptions
        {
            Sources     = [new BuildSource { Roots = [this.Steam] }, new BuildSource { Roots = [this.Gog] }],
            Target      = this.Build,
            Output      = patch,
            Level       = 3,
            Jobs        = 2,
            CopiedPaths = ["GameData/Squad/", "Plugins", "EULA.txt"]
        });

        return patch;
    }

    [Fact]
    public void ACopiedPathIsNotInThePatch()
    {
        PatchManifest m = PatchFile.Open(BuildWithCopiedPaths()).Manifest;

        Assert.Equal(PatchManifest.CURRENT_VERSION, m.Version);
        Assert.Equal(["GameData/Squad", "Plugins", "EULA.txt"], m.CopiedPaths);
        Assert.DoesNotContain(m.Sources.Select(s => s.Path).Concat(m.Outputs.Select(o => o.Path)).Concat(m.Components.SelectMany(c => c.Remove)),
                              p => p.StartsWith("GameData/Squad/", StringComparison.Ordinal) || p.StartsWith("Plugins/", StringComparison.Ordinal) || p is "EULA.txt");
    }

    [Fact]
    public void ASideBySideApplyCopiesAFileAndADirectoryWhole()
    {
        string patch = BuildWithCopiedPaths();
        string output = Path.Combine(this.root, "out");

        InstallCheck check = new PatchApplier(PatchFile.Open(patch), this.Gog).Apply(new ApplyOptions { OutputDirectory = output });

        Assert.Equal("gog-03190", check.Variant);
        Assert.Equal([2], File.ReadAllBytes(Path.Combine(output, "GameData/Squad/part.dds")));
        Assert.Equal([3], File.ReadAllBytes(Path.Combine(output, "GameData/Squad/Mod/mod.cfg")));
        Assert.True(Directory.Exists(Path.Combine(output, "GameData/Squad/Empty")));
        Assert.Equal([4], File.ReadAllBytes(Path.Combine(output, "Plugins/store.dll")));
        Assert.Equal([6], File.ReadAllBytes(Path.Combine(output, "EULA.txt")));
    }

    [Fact]
    public void AnInstallWithoutACopiedPathStillApplies()
    {
        string patch = BuildWithCopiedPaths();
        Directory.Delete(Path.Combine(this.Gog, "Plugins"), true);
        File.Delete(Path.Combine(this.Gog, "EULA.txt"));
        string output = Path.Combine(this.root, "out");

        new PatchApplier(PatchFile.Open(patch), this.Gog).Apply(new ApplyOptions { OutputDirectory = output });

        Assert.False(Directory.Exists(Path.Combine(output, "Plugins")));
        Assert.False(File.Exists(Path.Combine(output, "EULA.txt")));
    }

    [Fact]
    public void AnInPlaceApplyLeavesACopiedPathAlone()
    {
        string patch = BuildWithCopiedPaths();
        // no source has this content, as with a mod's texture
        Write(this.Gog, "GameData/Squad/part.dds", [9]);
        Dictionary<string, string> stock = Tree(this.Gog);

        new PatchApplier(PatchFile.Open(patch), this.Gog).Apply(new ApplyOptions());

        Assert.Equal([9], File.ReadAllBytes(Path.Combine(this.Gog, "GameData/Squad/part.dds")));
        Assert.Equal([6], File.ReadAllBytes(Path.Combine(this.Gog, "EULA.txt")));
        Assert.DoesNotContain(InstallJournal.Load(this.Gog)!.Files, f => f.Path.StartsWith("GameData/Squad/", StringComparison.Ordinal) || f.Path is "EULA.txt");

        PatchReverter.Revert(this.Gog);
        Assert.Equal(stock.OrderBy(p => p.Key, StringComparer.Ordinal), Tree(this.Gog).OrderBy(p => p.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void ACopiedPathCannotBeAPattern()
    {
        PatchException error = Assert.Throws<PatchException>(() => PatchBuilder.Build(new BuildOptions
        {
            Sources     = [new BuildSource { Roots = [this.Steam] }],
            Target      = this.Build,
            Output      = Path.Combine(this.root, "pattern.rtpatch"),
            CopiedPaths = ["unins*"]
        }));

        Assert.Contains("unins*", error.Message);
    }

    [Theory, InlineData(PatchManifest.OLDEST_VERSION, true), InlineData(PatchManifest.CURRENT_VERSION, true), InlineData(PatchManifest.OLDEST_VERSION - 1, false), InlineData(PatchManifest.CURRENT_VERSION + 1, false)]
    public void OnlyKnownManifestVersionsAreRead(int version, bool readable)
    {
        string patch = Path.Combine(this.root, "version.rtpatch");
        using (PatchFileWriter writer = new(patch, 3, 27, 1))
        {
            writer.Finish(new PatchManifest { Version = version, Platform = Platform.WINDOWS });
        }

        if (readable)
        {
            Assert.Equal(version, PatchFile.Open(patch).Manifest.Version);
        }
        else
        {
            Assert.Throws<InvalidDataException>(() => PatchFile.Open(patch));
        }
    }

    [Fact]
    public void BuildWithoutStockLayoutIsRejected()
    {
        Directory.Delete(Path.Combine(this.Build, "saves"), true);
        PatchException error = Assert.Throws<PatchException>(() => PatchBuilder.Build(Options(Path.Combine(this.root, "other.rtpatch"))));
        Assert.Contains("saves", error.Message);
    }

    // Only a CoreCLR release leaves out stock's Mono runtime, and an in-place apply then takes it out of the install.
    [Fact]
    public void CoreClrBuildRemovesTheStockMonoRuntime()
    {
        const string RUNTIME = "MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll";
        Write(this.Steam, RUNTIME, [1, 2, 3]);
        Write(this.Gog, RUNTIME, [1, 2, 3]);
        Write(this.Gog, "MonoBleedingEdge/etc/mono/config", [4]);
        Dictionary<string, string> stockTree = Tree(this.Gog);
        string patch = Path.Combine(this.root, "coreclr.rtpatch");

        PatchException error = Assert.Throws<PatchException>(() => PatchBuilder.Build(Options(patch)));
        Assert.Contains("MonoBleedingEdge", error.Message);

        Write(this.Build, "CoreCLR/native/coreclr.dll", [5, 6]);
        PatchBuilder.Build(Options(patch));
        new PatchApplier(PatchFile.Open(patch), this.Gog).Apply(new ApplyOptions());
        Assert.False(Directory.Exists(Path.Combine(this.Gog, "MonoBleedingEdge")));
        Assert.True(File.Exists(Path.Combine(this.Gog, "CoreCLR/native/coreclr.dll")));

        PatchReverter.Revert(this.Gog);
        Assert.Equal(stockTree.OrderBy(p => p.Key, StringComparer.Ordinal), Tree(this.Gog).OrderBy(p => p.Key, StringComparer.Ordinal));
    }

    // The Retooled macOS player ships MainMenu.nib as a bundle, where stock has a file of that name.
    [Fact]
    public void InPlaceTurnsAStockFileIntoADirectoryAndBack()
    {
        const string BUNDLE = "KSP_x64_Data/MainMenu.nib";
        Write(this.Steam, BUNDLE, [1, 2, 3]);
        Write(this.Gog, BUNDLE, [1, 2, 3]);
        Write(this.Build, BUNDLE + "/keyedobjects.nib", [4, 5]);
        Write(this.Build, BUNDLE + "/designable.nib", [6]);
        Dictionary<string, string> stockTree = Tree(this.Gog);
        string patch = Path.Combine(this.root, "bundle.rtpatch");
        PatchBuilder.Build(Options(patch));

        new PatchApplier(PatchFile.Open(patch), this.Gog).Apply(new ApplyOptions());
        Assert.Equal([4, 5], File.ReadAllBytes(Path.Combine(this.Gog, BUNDLE, "keyedobjects.nib")));
        Assert.Equal([6], File.ReadAllBytes(Path.Combine(this.Gog, BUNDLE, "designable.nib")));

        Write(this.Gog, BUNDLE + "/.DS_Store", [7]);
        PatchReverter.Revert(this.Gog);
        Assert.Equal(stockTree.OrderBy(p => p.Key, StringComparer.Ordinal), Tree(this.Gog).OrderBy(p => p.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void AFailedApplyPutsBackFilesAndDirectoriesThatSwappedPlaces()
    {
        Write(this.Steam, "KSP_x64_Data/MainMenu.nib", [1, 2, 3]);
        Write(this.Gog, "KSP_x64_Data/MainMenu.nib", [1, 2, 3]);
        Write(this.Build, "KSP_x64_Data/MainMenu.nib/keyedobjects.nib", [4, 5]);
        Write(this.Steam, "KSP_x64_Data/Folder/file.bin", [1, 2, 3]);
        Write(this.Gog, "KSP_x64_Data/Folder/file.bin", [1, 2, 3]);
        Write(this.Build, "KSP_x64_Data/Folder", [4, 5]);
        List<string> directories = Directories(this.Gog);
        Dictionary<string, string> stock = Tree(this.Gog);
        string patch = Path.Combine(this.root, "swapped.rtpatch");
        PatchBuilder.Build(Options(patch));

        Assert.ThrowsAny<SystemException>(() => new PatchApplier(PatchFile.Open(patch), this.Gog).Apply(new ApplyOptions
        {
            BeforeMove = _ => Directory.CreateDirectory(Path.Combine(this.Gog, InstallJournal.DIRECTORY, "journal.json.tmp"))
        }));

        Assert.Equal(stock.OrderBy(p => p.Key, StringComparer.Ordinal), Tree(this.Gog).OrderBy(p => p.Key, StringComparer.Ordinal));
        Assert.Equal(directories, Directories(this.Gog));
    }

    [Fact]
    public void InPlaceTurnsAStockDirectoryIntoAFileAndBack()
    {
        const string FOLDER = "KSP_x64_Data/Folder";
        Write(this.Steam, FOLDER + "/file.bin", [1, 2, 3]);
        Write(this.Gog, FOLDER + "/file.bin", [1, 2, 3]);
        Write(this.Build, FOLDER, [4]);
        Dictionary<string, string> stockTree = Tree(this.Gog);
        string patch = Path.Combine(this.root, "folder.rtpatch");
        PatchBuilder.Build(Options(patch));

        new PatchApplier(PatchFile.Open(patch), this.Gog).Apply(new ApplyOptions());
        Assert.Equal([4], File.ReadAllBytes(Path.Combine(this.Gog, FOLDER)));

        PatchReverter.Revert(this.Gog);
        Assert.Equal(stockTree.OrderBy(p => p.Key, StringComparer.Ordinal), Tree(this.Gog).OrderBy(p => p.Key, StringComparer.Ordinal));
    }

    // older applies listed the files they removed last
    [Fact]
    public void RevertReadsAJournalThatListsRemovedFilesLast()
    {
        Applier(this.Gog).Apply(new ApplyOptions());
        InstallJournal journal = InstallJournal.Load(this.Gog)!;
        journal.Files = [..journal.Files.OrderBy(f => f.Action == JournalAction.REMOVED)];
        journal.Save(this.Gog);

        PatchReverter.Revert(this.Gog);
        Assert.Equal(this.gogTree.OrderBy(p => p.Key, StringComparer.Ordinal), Tree(this.Gog).OrderBy(p => p.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void RevertLeavesADirectoryTheApplyDidNotMake()
    {
        Applier(this.Gog).Apply(new ApplyOptions());
        Write(this.Gog, "KSP_x64_Data/gone.assets/mine.txt", [1]);

        // an IOException on Unix, an UnauthorizedAccessException on Windows
        Assert.ThrowsAny<SystemException>(() => PatchReverter.Revert(this.Gog));
        Assert.True(File.Exists(Path.Combine(this.Gog, "KSP_x64_Data/gone.assets/mine.txt")));
        Assert.True(InstallJournal.Exists(this.Gog));

        File.Delete(Path.Combine(this.Gog, "KSP_x64_Data/gone.assets/mine.txt"));
        Directory.Delete(Path.Combine(this.Gog, "KSP_x64_Data/gone.assets"));
        PatchReverter.Revert(this.Gog);
        Assert.Equal(this.gogTree.OrderBy(p => p.Key, StringComparer.Ordinal), Tree(this.Gog).OrderBy(p => p.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void CommandLineBuildsChecksAndApplies()
    {
        string patch = Path.Combine(this.root, "cli.rtpatch"), output = Path.Combine(this.root, "out");
        Assert.Equal(0, Program.Main([
            "build", "--source", "steam=" + this.Steam, "--source", this.Gog, "--target", this.Build,
            "--out", patch, "--level", "3"
        ]));

        Assert.True(File.Exists(Path.Combine(this.root, "cli.report.txt")));
        Assert.Equal(["steam", "gog-03190"], PatchFile.Open(patch).Manifest.Variants.Select(v => v.Id));
        Assert.Equal(0, Program.Main(["check", "--install", this.Gog, "--patch", patch]));
        Assert.Equal(0, Program.Main(["apply", "--install", this.Gog, "--patch", patch, "--out", output]));
        Assert.Equal(Shipped().OrderBy(p => p.Key, StringComparer.Ordinal), Tree(output).OrderBy(p => p.Key, StringComparer.Ordinal));
        Assert.Equal(2, Program.Main(["apply", "--install", this.Gog, "--patch", patch]));
    }

    private sealed class SyncProgress(Action<PatchProgress> report) : IProgress<PatchProgress>
    {
        public void Report(PatchProgress value) => report(value);
    }
}
