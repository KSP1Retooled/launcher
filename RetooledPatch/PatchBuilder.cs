using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO.Enumeration;
using System.Text;
using JetBrains.Annotations;
using KSP.Retooled.Launcher.Common;
using KSP.Retooled.Patch.Exceptions;
using KSP.Retooled.Patch.IO;
using KSP.Retooled.Patch.Models.Journal;
using KSP.Retooled.Patch.Models.Manifest;
using KSP.Retooled.Patch.Patcher;
using KSP.Retooled.Patch.UnityFS;
using KSP.Retooled.Patch.Utils;
using Microsoft.Extensions.Logging;
using Microsoft.Win32.SafeHandles;
using ZstdSharp;

namespace KSP.Retooled.Patch;

/// <summary>
/// Builds one patch file that turns any of several stock installs into the same retooled build (thread #241). The
/// first source is planned in full: an output is either identical to a stock file or a sequence of runs, copies of
/// identical stock bytes found anywhere in scope (<see cref="CopyMatcher"/>) and, for the gaps between them, bsdiff
/// against the stock file at the same path or a literal, whichever compresses smaller. Each further source reuses
/// every recipe whose stock files it has with the same content, and only the remaining outputs are planned again
/// against its files. Those recipes go into the same section as the first source's, next to the other recipes for the
/// same output. Recipes with identical blobs share one copy of them, and zstd finds what is common to similar ones.
/// </summary>
public static partial class PatchBuilder
{
    /// <summary>
    /// Target window diffed against one reference window (at most 1.5× this), sharing one suffix sort.
    /// </summary>
    private const int CHUNK_SIZE = 64 << 20;
    /// <summary>
    /// What a worker can hold at its largest: a reference window, its suffix array and the sort's symbols.
    /// </summary>
    private const long JOB_MEMORY = 1L << 30;

    /// <summary>
    /// Gaps shorter than this, or windows with fewer gap bytes than <see cref="MIN_DIFF_WINDOW"/>, stay literal.
    /// </summary>
    private const int MIN_DIFF_GAP = 4 << 10;
    private const int MIN_DIFF_WINDOW = 256 << 10;

    /// <summary>
    /// The largest zstd window (512 MB) that the builder chooses by itself. An apply needs that much memory for each
    /// section that has such a window.
    /// </summary>
    internal const int MAX_AUTOMATIC_WINDOW = 29;

    /// <summary>
    /// Never part of a stock base or a shipped build: user data, logs, Unity's backup folders, the part icon / craft
    /// caches KSP writes at runtime (absent from a fresh install, different in every played one), the folder metadata
    /// Finder and Explorer write, and a patched install's journal. Debug symbols are shipped when the build has them:
    /// the build decides which ones a patch carries.
    /// </summary>
    private static readonly string[] DefaultExcludes =
    [
        "saves/*",
        "saves-backup/*",
        "Logs/*",
        "Screenshots/*",
        "thumbs/*",
        "@thumbs/*",
        "*/@thumbs/*",
        "*.loadmeta",
        "CKAN/*",
        "Ships-Old/*",
        "Notes/*",
        "PluginData/*",
        "settings.cfg",
        "*.log",
        "dataLog.*",
        "rt_dump.txt",
        ".DS_Store",
        "*/.DS_Store",
        "Thumbs.db",
        "*/Thumbs.db",
        "desktop.ini",
        "*/desktop.ini",
        "*_BackUpThisFolder_ButDontShipItWithYourGame/*",
        $"{InstallJournal.DIRECTORY}/*"
    ];

    /// <summary>
    /// Stock content under an excluded folder: the scenario and training saves.
    /// </summary>
    private static readonly string[] StockSaves = ["saves/scenarios/*", "saves/training/*"];

    /// <summary>
    /// DLC components first so their prefixes win; core takes everything else.
    /// </summary>
    private static readonly (string Name, string? Requires)[] Components =
    [
        ("makinghistory", "GameData/SquadExpansion/MakingHistory"),
        ("serenity", "GameData/SquadExpansion/Serenity"),
        ("core", null)
    ];

    /// <summary>
    /// One job per logical core, unless that would need more memory than this machine or container has.
    /// </summary>
    public static int DefaultJobs => (int)Math.Clamp(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / JOB_MEMORY,
                                                       1, Environment.ProcessorCount);

    public static BuildResult Build(BuildOptions o)
    {
        if (o.Sources.Count is 0) throw new PatchException("no sources");

        string targetPath = Path.GetFullPath(o.Target);
        string outPath = Path.GetFullPath(o.Output);
        List<string> copied = [..o.CopiedPaths.Select(p => p.Replace('\\', '/').TrimEnd('/'))];
        if (copied.FirstOrDefault(p => p.IndexOfAny(['*', '?']) >= 0) is { } pattern)
        {
            throw new PatchException($"{pattern} is a pattern: an apply copies exact paths");
        }

        string[] excludes = [..DefaultExcludes, ..o.Excludes, ..copied, ..copied.Select(p => p + "/*")];
        string[] targetExcludes = [..excludes, ..o.TargetExcludes];

        Stopwatch clock = Stopwatch.StartNew();
        List<string> emptyDirectories = [];
        List<FileEntry> targetFiles = Walk(targetPath, targetExcludes, emptyDirectories);
        Platform platform = o.Platform ?? DetectPlatform(targetPath);

        ILogger logger = o.Logger;
        using ScratchDirectory spool = ScratchDirectory.Create(outPath + ".spool");
        BundleCache bundles = new(Path.Combine(spool.Path, "bundles"), logger);
        List<SourceInstall> sources = LoadSources(o.Sources, excludes, bundles);
        foreach (SourceInstall source in sources)
        {
            CheckLayout(source, targetFiles, targetPath);
        }

        // An apply finds a bundle entry by looking for a file at one of its
        // parent paths, so a stock entry and a file in the build can't share
        // a path.
        HashSet<string> entryPaths =
        [
            with(StringComparer.OrdinalIgnoreCase),
            ..sources.SelectMany(s => s.Files)
                     .Where(f => f.inBundle)
                     .Select(f => f.relative)
        ];

        if (targetFiles.FirstOrDefault(t => entryPaths.Contains(t.relative)) is { } clash)
        {
            throw new PatchException(
                $"{clash.relative} is a file in the build but a bundle entry in a source");
        }

        // Each rebuilt bundle is planned as its entries, so that the entries
        // are diffed against the uncompressed stock entries.
        Dictionary<FileEntry, BundleLayout> rebuilt =
            RebuiltBundles(targetFiles, sources, bundles);
        List<FileEntry> planned =
        [
            ..targetFiles.Where(t => !rebuilt.ContainsKey(t)),
            ..rebuilt.Keys.SelectMany(b => BundleEntries([b], bundles))
        ];

        int entryCount = planned.Count(t => t.inBundle);
        IEnumerable<string> sourceCounts = sources.Select(s =>
        {
            int inBundles = s.Files.Count(f => f.inBundle);
            return $"{s.Id} ({s.Files.Count - inBundles} files, {inBundles} in bundles)";
        });

        logger.LogInformation("Target {TargetFilesCount} files ({RebuiltCount} compressed bundles rebuilt from {EntryCount} entries, {Platform}), sources {Join:l}",
                              targetFiles.Count, rebuilt.Count, entryCount, platform, string.Join(", ", sourceCounts));

        Parallel.ForEach(sources.SelectMany(s => s.Files).Concat(planned),
                         new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount },
                         f => _ = f.Hash);

        logger.LogInformation("Hashed in {ElapsedTotalSeconds:F0}s", clock.Elapsed.TotalSeconds);

        PatchManifest manifest = new() { Platform = platform, CopiedPaths = copied };
        Dictionary<(string, string), int> sourceIndex = new();

        int SourceIndex(FileEntry stock)
        {
            if (sourceIndex.TryGetValue((stock.relative, stock.Hash), out int index)) return index;

            sourceIndex[(stock.relative, stock.Hash)] = index = manifest.Sources.Count;
            manifest.Sources.Add(new SourceFile { Path = stock.relative, Size = stock.size, Sha256 = stock.Hash });
            return index;
        }

        foreach (SourceInstall source in sources)
        {
            manifest.Variants.Add(new Variant { Id = source.Id, Files = [..source.Files.Select(SourceIndex).Order()] });
        }

        List<FileEntry> ordered =
        [
            ..planned.OrderBy(t => t.component)
                     .ThenBy(t => t.relative, StringComparer.OrdinalIgnoreCase)
        ];
        Dictionary<FileEntry, List<PlannedRecipe>> recipes = ordered.ToDictionary(t => t, _ => new List<PlannedRecipe>());

        StringBuilder report = new();
        for (int v = 0; v < sources.Count; v++)
        {
            SourceInstall source = sources[v];
            HashSet<int> has = [..manifest.Variants[v].Files];
            List<FileEntry> pending = [..ordered.Where(t => !recipes[t].Any(r => r.Recipe.Inputs().All(has.Contains)))];
            logger.LogInformation("{SourceId:l}: {OrderedCount} outputs reuse earlier recipes, {PendingCount} to plan", source.Id, ordered.Count - pending.Count, pending.Count);
            if (pending.Count is 0) continue;

            List<PlannedOutput> plans = PlanSource(source.Files, pending, spool.Path, o.Jobs, o.CopyMatchWindow,
                                                   logger, clock);
            foreach (PlannedOutput plan in plans)
            {
                recipes[plan.target].Add(new PlannedRecipe(ToRecipe(plan, SourceIndex), plan, source.Id));
            }

            Report(report, source.Id, plans);
        }

        IEnumerable<OutputFile> outputs = ordered.Select(target => new OutputFile
        {
            Path       = target.relative,
            Size       = target.size,
            Sha256     = target.Hash,
            Component  = target.component,
            Executable = IsExecutable(target),
            Recipes    = [..recipes[target].Select(r => r.Recipe)]
        });

        // A rebuilt bundle has no hash. The apply doesn't compress data the
        // same way that Unity does, so the rebuilt bytes differ from the
        // build's. The apply checks each entry's hash instead.
        IEnumerable<OutputFile> bundleOutputs = rebuilt.Select(b => new OutputFile
        {
            Path      = b.Key.relative,
            Component = b.Key.component,
            Bundle    = b.Value
        });

        // A rebuilt bundle has no blobs, so sorting it in here does not change
        // the order of the blobs in the sections.
        manifest.Outputs =
        [
            ..outputs.Concat(bundleOutputs)
                     .OrderBy(t => t.Component)
                     .ThenBy(t => t.Path, StringComparer.OrdinalIgnoreCase)
        ];

        manifest.Components =
        [
            ..Components.Select((c, i) => new Component
            {
                Name = c.Name,
                Requires = c.Requires,
                Remove = RemovedStockFiles(sources, targetFiles, i),
                Directories = [..emptyDirectories.Where(d => ComponentOf(d + "/") == i)]
            })
        ];

        GC.Collect(2, GCCollectionMode.Forced, true, true);
        WriteFile(outPath, manifest, [..ordered.Select(t => recipes[t])], o, report);
        logger.LogInformation("Wrote {OutPath:l} ({Length:F1} MB) at {ElapsedTotalSeconds:F0}s", outPath, new FileInfo(outPath).Length / 1048576d, clock.Elapsed.TotalSeconds);
        return new BuildResult(manifest, report.ToString());
    }

    private static Platform DetectPlatform(string target)
    {
        if (File.Exists(Path.Combine(target, "KSP_x64.exe"))) return Platform.WINDOWS;
        if (File.Exists(Path.Combine(target, "KSP.x86_64"))) return Platform.LINUX;
        if (Directory.Exists(Path.Combine(target, "KSP.app"))) return Platform.MACOS;

        throw new PatchException($"{target} has no KSP player (KSP_x64.exe, KSP.x86_64 or KSP.app); pass the platform explicitly");
    }

    private static List<SourceInstall> LoadSources(
        IReadOnlyList<BuildSource> sources, string[] excludes, BundleCache bundles)
    {
        List<SourceInstall> loaded = [];
        foreach (BuildSource source in sources)
        {
            if (source.Roots.Count is 0) throw new PatchException("a source has no directories");

            Dictionary<string, FileEntry> files = new(StringComparer.OrdinalIgnoreCase);
            foreach (string root in source.Roots)
            {
                foreach (FileEntry file in Walk(Path.GetFullPath(root), excludes))
                {
                    files[file.relative] = file;
                }
            }

            // Stock keeps much of its content compressed in bundles. Adding the
            // files inside them as sources lets outputs copy from, and diff
            // against, that content.
            foreach (FileEntry entry in BundleEntries(files.Values, bundles))
            {
                files.TryAdd(entry.relative, entry);
            }

            string name = source.Name ?? BuildId(source.Roots) ?? Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(source.Roots[0])));
            string id = name;
            for (int n = 2; loaded.Any(l => l.Id == id); n++)
            {
                id = $"{name}-{n}";
            }

            loaded.Add(new SourceInstall(id, [..files.Values.OrderBy(f => f.relative, StringComparer.OrdinalIgnoreCase)]));
        }

        return loaded;
    }

    /// <summary>
    /// <c>steam-03190</c> from buildID64.txt / buildID.txt (<c>build id = 03190</c>, <c>distribution name = Steam</c>).
    /// </summary>
    private static string? BuildId(IEnumerable<string> roots)
    {
        foreach (string root in roots)
        {
            foreach (string name in BuildIdFile.Names)
            {
                string path = Path.Combine(root, name);
                if (!File.Exists(path)) continue;

                string? build = BuildIdFile.Value(path, "build id");
                if (build is null) continue;

                string distribution = (BuildIdFile.Value(path, "distribution name") ?? "ksp").ToLowerInvariant().Replace(' ', '-');
                return $"{distribution}-{build}";
            }
        }

        return null;
    }

    /// <summary>
    /// Lists the files inside every UnityFS bundle in <paramref name="files"/>,
    /// each at <c>[path-to-bundle]/[path-in-bundle]</c>.
    /// </summary>
    private static List<FileEntry> BundleEntries(IEnumerable<FileEntry> files, BundleCache bundles)
    {
        ConcurrentBag<FileEntry> entries = [];
        ParallelOptions parallel = new() { MaxDegreeOfParallelism = Environment.ProcessorCount };
        Parallel.ForEach(files, parallel, file =>
        {
            if (!BundleFile.IsBundle(file.full))
            {
                return;
            }

            foreach ((string name, string full, long size) in bundles.Extract(file).Entries)
            {
                string relative = $"{file.relative}/{name}";
                entries.Add(new FileEntry(relative, full, size, file.component, true));
            }
        });

        return [..entries.OrderBy(e => e.relative, StringComparer.Ordinal)];
    }

    /// <summary>
    /// Finds the bundles in the build that an apply rebuilds from their
    /// entries: every bundle with a <see cref="BundleFile.Layout"/> that
    /// differs from stock in at least one source.
    /// </summary>
    private static Dictionary<FileEntry, BundleLayout> RebuiltBundles(
        List<FileEntry> targetFiles, List<SourceInstall> sources, BundleCache bundles)
    {
        List<Dictionary<string, FileEntry>> byPath =
        [
            ..sources.Select(s => s.Files.ToDictionary(
                f => f.relative, StringComparer.OrdinalIgnoreCase))
        ];

        bool Unchanged(Dictionary<string, FileEntry> source, FileEntry file) =>
            source.TryGetValue(file.relative, out FileEntry? stock)
            && stock.size == file.size
            && stock.Hash == file.Hash;

        ConcurrentDictionary<FileEntry, BundleLayout> rebuilt = new();
        ParallelOptions parallel = new() { MaxDegreeOfParallelism = Environment.ProcessorCount };
        Parallel.ForEach(targetFiles, parallel, file =>
        {
            if (!BundleFile.IsBundle(file.full))
            {
                return;
            }

            // A bundle that every source has unchanged is copied as it is.
            if (byPath.All(s => Unchanged(s, file)))
            {
                return;
            }

            // A bundle without a layout stays a file. If it is uncompressed,
            // its bytes already contain its entries unchanged, so copies from
            // the stock entries still match it.
            if (bundles.Extract(file).BundleLayout is { } layout)
            {
                rebuilt[file] = layout;
            }
        });

        return new Dictionary<FileEntry, BundleLayout>(rebuilt);
    }

    private static bool Excluded(string relative, string[] excludes) => excludes.Any(e => FileSystemName.MatchesSimpleExpression(e, relative))
                                                                     && !StockSaves.Any(e => FileSystemName.MatchesSimpleExpression(e, relative));

    /// <summary>
    /// The files under <paramref name="root"/>; <paramref name="emptyDirectories"/> collects the directories with no
    /// entries.
    /// </summary>
    private static List<FileEntry> Walk(string root, string[] excludes, List<string>? emptyDirectories = null)
    {
        if (!Directory.Exists(root)) throw new PatchException($"{root} does not exist");

        List<FileEntry> files = [];
        Stack<string> pending = new([root]);
        while (pending.Count > 0)
        {
            string directory = pending.Pop();
            if (emptyDirectories is not null && directory != root && !Directory.EnumerateFileSystemEntries(directory).Any())
            {
                string relative = Path.GetRelativePath(root, directory).Replace('\\', '/');
                if (!Excluded(relative + "/", excludes))
                {
                    emptyDirectories.Add(relative);
                }
            }

            foreach (string sub in Directory.EnumerateDirectories(directory))
            {
                pending.Push(sub);
            }

            foreach (string full in Directory.EnumerateFiles(directory))
            {
                string relative = Path.GetRelativePath(root, full).Replace('\\', '/');
                if (Excluded(relative, excludes)) continue;

                // dev GameData is largely symlinks into a stock install; a link's own FileInfo has the link's length
                FileInfo info = new(full);
                long size = info.LinkTarget is null ? info.Length : ((FileInfo)info.ResolveLinkTarget(true)!).Length;
                files.Add(new FileEntry(relative, full, size, ComponentOf(relative)));
            }
        }

        return files;
    }

    private static int ComponentOf(string relative)
    {
        for (int c = 0; c < Components.Length; c++)
        {
            if (Components[c].Requires is not { } prefix || relative.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase)) return c;
        }

        throw new UnreachableException();
    }

    private static bool IsCore(FileEntry file) => Components[file.component].Requires is null;

    private static bool InScope(FileEntry stock, FileEntry target) => stock.component == target.component || IsCore(stock);

    private static string TopLevel(FileEntry file) => file.relative.Split('/')[0];

    /// <summary>
    /// An in-place apply removes every stock file the build does not ship, so the build must be a release with stock's
    /// layout: a build missing a whole stock top-level entry (GameData, Ships, the player) would delete it. A CoreCLR
    /// release alone has no MonoBleedingEdge, and there the apply should delete stock's: a CoreCLR player does not use it,
    /// and Special K, finding it, crashes the game (Builder.StockMonoRuntime).
    /// </summary>
    private static void CheckLayout(SourceInstall source, List<FileEntry> targetFiles, string targetPath)
    {
        HashSet<string> shipped = targetFiles.Select(TopLevel).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool coreClr = shipped.Contains("CoreCLR");
        List<string> missing =
        [
            ..source.Files.Where(IsCore).Select(TopLevel).Distinct(StringComparer.OrdinalIgnoreCase)
                    .Where(n => !shipped.Contains(n) && !(coreClr && n.Equals("MonoBleedingEdge", StringComparison.OrdinalIgnoreCase)))
                    .Order(StringComparer.OrdinalIgnoreCase)
        ];

        if (missing.Count > 0)
        {
            throw new PatchException($"{targetPath} has none of {source.Id}'s {string.Join(", ", missing)}: patch a release build (Builder.Build -retooledRelease), which has stock's layout");
        }
    }

    /// <summary>
    /// ELF and Mach-O binaries and scripts, which need the executable mode on Linux and macOS.
    /// </summary>
    private static bool IsExecutable(FileEntry file)
    {
        if (file.size < 4) return false;

        Span<byte> magic = stackalloc byte[4];
        using (FileStream stream = File.OpenRead(file.full)) stream.ReadExactly(magic);
        uint word = BinaryPrimitives.ReadUInt32BigEndian(magic);
        return word is 0x7F454C46 or 0xFEEDFACE or 0xFEEDFACF or 0xCEFAEDFE or 0xCFFAEDFE or 0xCAFEBABE
            || (magic[0] == '#' && magic[1] == '!');
    }

    /// <summary>
    /// Plans <paramref name="targets"/> against one source's files: whole-file matches, copy runs, then diffs.
    /// </summary>
    private static List<PlannedOutput> PlanSource(
        List<FileEntry> stock,
        List<FileEntry> targets,
        string spool,
        int jobs,
        long copyMatchWindow,
        ILogger logger,
        Stopwatch clock)
    {
        List<PlannedOutput> plans = Plan(stock, targets);
        logger.LogInformation("Planned in {ElapsedTotalSeconds:F0}s: {UnchangedCount} unchanged, {SameCount} with a same-path reference, {NewCount} new", clock.Elapsed.TotalSeconds, plans.Count(p => p.same is not null), plans.Count(p => p.reference is not null), plans.Count(p => p.same is null && p.reference is null));
        List<DiffJob> work = Layout(plans, stock, jobs, copyMatchWindow, logger);
        logger.LogInformation("Matched copies in {ElapsedTotalSeconds:F0}s", clock.Elapsed.TotalSeconds);
        Diff(work, spool, jobs, logger);

        // Writing the patch starts zstd's workers, whose native memory the GC can't see, so nothing else will prompt it
        // to give back the gigabytes the diff workers held.
        GC.Collect();
        logger.LogInformation("Diffed in {ElapsedTotalSeconds:F0}s", clock.Elapsed.TotalSeconds);
        return plans;
    }

    private static List<PlannedOutput> Plan(List<FileEntry> baseFiles, List<FileEntry> targetFiles)
    {
        Dictionary<string, FileEntry> byPath = baseFiles.ToDictionary(f => f.relative, StringComparer.OrdinalIgnoreCase);
        ILookup<long, FileEntry> bySize = baseFiles.ToLookup(f => f.size);
        List<PlannedOutput> plans = [..targetFiles.Select(t => new PlannedOutput(t))];
        Parallel.ForEach(plans, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, plan =>
        {
            FileEntry target = plan.target;
            byPath.TryGetValue(target.relative, out FileEntry? samePath);
            if (samePath is not null && !InScope(samePath, target)) samePath = null;

            // identical content anywhere in scope; the same path first so in-place applies skip it entirely
            IOrderedEnumerable<FileEntry> candidates = bySize[target.size].Where(b => InScope(b, target)).OrderBy(b => b == samePath ? 0 : 1);
            plan.same = candidates.FirstOrDefault(b => b.Hash == target.Hash);
            if (plan.same is null && samePath is { size: > 0 }) plan.reference = samePath;
        });

        return plans;
    }

    /// <summary>
    /// Whether a file is large enough for the copy matcher to index or match.
    /// </summary>
    private static bool Indexable(FileEntry file) => file.size >= MIN_DIFF_GAP;

    /// <summary>
    /// Splits every changed output into copy runs and gaps; returns one diff job per target window with gaps.
    /// </summary>
    private static List<DiffJob> Layout(
        List<PlannedOutput> plans,
        List<FileEntry> baseFiles,
        int jobs,
        long copyMatchWindow,
        ILogger logger)
    {
        List<PlannedOutput> changed = [..plans.Where(p => p.same is null)];
        if (changed.Count is 0) return [];

        List<FileEntry> stock =
        [
            ..baseFiles.Where(Indexable)
                       .OrderBy(f => IsCore(f) ? 0 : 1)
                       .ThenBy(f => f.relative, StringComparer.OrdinalIgnoreCase)
        ];

        using CopyMatcher matcher = new(stock, copyMatchWindow);
        logger.LogInformation("Indexed {MatcherCount} chunks of {StockCount} stock files", matcher.Count, stock.Count);

        ConcurrentBag<DiffJob> work = [];
        ParallelForEach(changed, jobs, plan =>
        {
            FileEntry target = plan.target;
            List<CopyRun> runs = Indexable(target)
                ? matcher.Match(target, s => InScope(s, target))
                : [];

            List<PlannedSegment?> slots = [];
            Dictionary<long, List<(int, long, int)>> windows = new();

            void Gap(long start, long end)
            {
                // split at window boundaries so each piece belongs to exactly one target window
                while (start < end)
                {
                    long windowIndex = start / CHUNK_SIZE;
                    long pieceEnd = Math.Min(end, (windowIndex + 1) * CHUNK_SIZE);
                    slots.Add(null);
                    if (!windows.TryGetValue(windowIndex, out List<(int, long, int)>? gaps)) windows[windowIndex] = gaps = [];
                    gaps.Add((slots.Count - 1, start, (int)(pieceEnd - start)));
                    start = pieceEnd;
                }
            }

            long at = 0;
            foreach (CopyRun run in runs)
            {
                Gap(at, run.Start);
                slots.Add(new PlannedSegment(Segment.Copy(-1, run.SourceOffset, run.Length), run.Start, run.Source));
                at = run.End;
            }

            Gap(at, target.size);
            if (at > target.size || runs.Zip(runs.Skip(1)).Any(p => p.First.End > p.Second.Start))
            {
                throw new InvalidOperationException($"overlapping copy runs in {target.relative}");
            }

            plan.segments = [..slots];

            foreach ((long windowIndex, List<(int, long, int)> gaps) in windows)
            {
                work.Add(ReferenceWindow(plan, windowIndex, gaps));
            }
        });

        return [..work];

        static void ParallelForEach(List<PlannedOutput> changed, int jobs, [InstantHandle] Action<PlannedOutput> body)
        {
            Parallel.ForEach(changed, new ParallelOptions { MaxDegreeOfParallelism = jobs }, body);
        }
    }

    /// <summary>
    /// The stock window a target window is diffed against: same relative position, padded a quarter chunk each side.
    /// </summary>
    private static DiffJob ReferenceWindow(PlannedOutput plan, long windowIndex, List<(int, long, int)> gaps)
    {
        if (plan.reference is null) return new DiffJob(plan, gaps, 0, 0);

        long newSize = plan.target.size, refSize = plan.reference.size;
        long newOffset = windowIndex * CHUNK_SIZE, newEnd = Math.Min(newSize, newOffset + CHUNK_SIZE);
        double scale = (double)refSize / newSize;
        long refStart = Math.Max(0, (long)(newOffset * scale) - (CHUNK_SIZE / 4));
        long refEnd = Math.Min(refSize, (long)(newEnd * scale) + (CHUNK_SIZE / 4));
        if (refSize <= (CHUNK_SIZE * 3L) / 2) (refStart, refEnd) = (0, refSize);
        refEnd = Math.Min(refEnd, refStart + ((CHUNK_SIZE * 3L) / 2));
        return new DiffJob(plan, gaps, refStart, (int)(refEnd - refStart));
    }

    private static void Diff(List<DiffJob> work, string spool, int jobs, ILogger logger)
    {
        List<DiffJob> ordered = [..work.OrderByDescending(j => j.RefLength + j.GapBytes)];
        int done = 0;
        int largest = ordered.Count is 0 ? 0 : ordered.Max(j => j.RefLength);

        // A window's arrays reach a gigabyte, and allocating them per job leaves the GC to stop every worker to collect
        // and compact them. So they are reused, from a bag rather than per thread, because a pool can use more threads
        // than it runs at once, and at most one workspace per window can then be in use.
        ConcurrentBag<DiffWorkspace> workspaces = [];

        // Sorting is limited by memory bandwidth, so a job for every hardware thread sorts no faster than one per core
        // and holds twice the memory. Half the jobs is the closest to that the runtime can tell.
        ParallelOptions windowOptions = new() { MaxDegreeOfParallelism = Math.Max(1, jobs / 2) };
        ParallelOptions gapOptions = new() { MaxDegreeOfParallelism = jobs };

        // Unbuffered, so that workers take the largest windows first rather than ranges of the list.
        Parallel.ForEach(Partitioner.Create(ordered, EnumerablePartitionerOptions.NoBuffering), windowOptions, job =>
        {
            Stopwatch clock = Stopwatch.StartNew();
            PlannedOutput output = job.Output;
            bool diffable = output.reference is not null && job.GapBytes >= MIN_DIFF_WINDOW;
            if (!workspaces.TryTake(out DiffWorkspace? workspace))
            {
                workspace = new DiffWorkspace(largest);
            }

            if (diffable)
            {
                Span<byte> reference = workspace.reference.AsSpan(0, job.RefLength);
                ReadRange(output.reference!.full, job.RefOffset, reference);
                SuffixSorter.Sort(reference, workspace.suffixes, workspace.symbols);
                BsDiff.PrefixIndex(reference, workspace.prefixes);
            }

            // A window's gaps share its read-only suffix array, and the windows with the most gap bytes take so much
            // longer than the rest that they would otherwise keep the whole build waiting on one core.
            long estimate = 0;
            Parallel.ForEach(job.Gaps, gapOptions, gap =>
            {
                (int slot, long offset, int length) = gap;
                byte[] newBytes = new byte[length];
                ReadRange(output.target.full, offset, newBytes);
                PlannedSegment segment = new(Segment.Literal(length), offset, Estimate: Compressed(newBytes));
                if (diffable && length >= MIN_DIFF_GAP)
                {
                    // raw patches are about as long as the new data (the diff stream is mostly zeros), so compare compressed sizes
                    Span<byte> reference = workspace.reference.AsSpan(0, job.RefLength);
                    byte[] patch = BsDiff.Diff(reference, workspace.suffixes, workspace.prefixes, newBytes);
                    long patchEstimate = Compressed(patch);
                    if (patchEstimate < segment.Estimate)
                    {
                        segment = SpoolDiff(output, offset, spool, reference, job.RefOffset, newBytes, patch, patchEstimate);
                    }
                }

                output.segments[slot] = segment;
                Interlocked.Add(ref estimate, segment.Estimate);
            });

            workspaces.Add(workspace);

            int n = Interlocked.Increment(ref done);
            if (job.GapBytes >= 1 << 20 || n == ordered.Count)
            {
                logger.LogInformation("[{Amount}/{OrderedCount}] {TargetRelative:l}: {GapsCount} gaps, {ObjGapBytes:F1} MB -> ~{Estimate:F2} MB ({ElapsedTotalSeconds:F1}s)",
                                      n, ordered.Count, output.target.relative, job.Gaps.Count, job.GapBytes / 1048576d, estimate / 1048576d, clock.Elapsed.TotalSeconds);
            }
        });
    }

    private static PlannedSegment SpoolDiff(PlannedOutput output, long offset, string spool, ReadOnlySpan<byte> reference, long refOffset,
                                            byte[] newBytes, byte[] patch, long estimate)
    {
        using (MemoryStream check = new(newBytes.Length))
        {
            BsPatch.Apply(reference, patch, check);
            if (!check.GetBuffer().AsSpan(0, (int)check.Length).SequenceEqual(newBytes))
            {
                throw new InvalidOperationException($"bsdiff round trip failed for {output.target.relative} at {offset}");
            }
        }

        string spoolFile = Path.Combine(spool, $"{Guid.NewGuid():N}.bsdiff");
        File.WriteAllBytes(spoolFile, patch);
        List<Extent> refs = [new(-1, refOffset, reference.Length)];
        return new PlannedSegment(Segment.Diff(refs, newBytes.Length, patch.Length), offset, output.reference, spoolFile, estimate);
    }

    /// <summary>
    /// Stand-alone zstd size at a fast level: decides diff vs literal and ranks the report.
    /// </summary>
    private static long Compressed(ReadOnlySpan<byte> bytes)
    {
        using Compressor compressor = new();
        return compressor.Wrap(bytes).Length;
    }

    private static void ReadRange(string path, long offset, Span<byte> bytes)
    {
        using SafeFileHandle handle = File.OpenHandle(path);
        for (int at = 0; at < bytes.Length;)
        {
            int n = RandomAccess.Read(handle, bytes[at..], offset + at);
            if (n is 0) throw new EndOfStreamException(path);

            at += n;
        }
    }

    /// <summary>
    /// A component's files in any source that the build does not ship, so in-place matches side-by-side.
    /// </summary>
    private static List<string> RemovedStockFiles(List<SourceInstall> sources, List<FileEntry> targetFiles, int component)
    {
        HashSet<string> shipped = targetFiles.Select(t => t.relative).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return
        [
            ..sources.SelectMany(s => s.Files)
                     .Where(b => b.component == component
                              && !b.inBundle
                              && !shipped.Contains(b.relative))
                     .Select(b => b.relative)
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .Order(StringComparer.OrdinalIgnoreCase)
        ];
    }

    private static Recipe ToRecipe(PlannedOutput plan, Func<FileEntry, int> sourceIndex)
    {
        if (plan.same is not null) return new Recipe { Same = sourceIndex(plan.same) };

        Recipe recipe = new() { Segments = [] };
        foreach ((Segment segment, _, FileEntry? fileEntry, _, _) in plan.segments.OfType<PlannedSegment>())
        {
            if (segment.Kind is SegmentKind.COPY) segment.File = sourceIndex(fileEntry!);
            foreach (Extent extent in segment.Refs ?? [])
            {
                extent.File = sourceIndex(fileEntry!);
            }

            recipe.Segments.Add(segment);
        }

        return recipe;
    }

    /// <summary>
    /// Writes one section per component, then the manifest. A section has the blobs of every source's recipes in output
    /// order, because an apply only reads forward through it. A recipe whose blobs are identical to an earlier recipe's
    /// for the same output points at those instead of repeating them. A recipe without blobs has no section.
    /// </summary>
    private static void WriteFile(string path, PatchManifest manifest, List<List<PlannedRecipe>> outputs, BuildOptions o, StringBuilder report)
    {
        List<PlannedBlobs> blobs = [..outputs.SelectMany(DistinctBlobs)];
        using PatchFileWriter writer = new(path, o.Level, o.Window, o.Jobs);
        byte[] buffer = new byte[1 << 20];
        foreach (IGrouping<int, PlannedBlobs> component in blobs.GroupBy(b => b.Output.target.component).OrderBy(g => g.Key))
        {
            string name = Components[component.Key].Name;
            int window = WindowFor(o.Window, component.Select(b => b.Distance));
            Stream stream = writer.BeginSection(name, window);
            int index = manifest.Sections.Count;
            foreach (PlannedBlobs planned in component)
            {
                foreach (PlannedRecipe recipe in planned.Recipes)
                {
                    recipe.Recipe.Section = index;
                    recipe.Recipe.Offset = stream.Position;
                }

                WriteBlobs(planned.Output, stream, buffer);
            }

            Section section = writer.EndSection();
            manifest.Sections.Add(section);
            report.AppendLine(CultureInfo.InvariantCulture, $"section {name,-32} {section.Size / 1048576.0,10:F1} MB -> {section.Length / 1048576.0,8:F1} MB (window {1L << window >> 20} MB)");
        }

        foreach (string source in outputs.SelectMany(r => r).Select(r => r.Source).Distinct())
        {
            long own = blobs.Where(b => b.Recipes[0].Source == source).Sum(b => b.Length);
            long shared = blobs.Sum(b => b.Length * b.Recipes.Skip(1).Count(r => r.Source == source));
            report.AppendLine(CultureInfo.InvariantCulture, $"blobs of {source,-31} {own / 1048576.0,10:F1} MB stored, {shared / 1048576.0,8:F1} MB shared with an earlier source");
        }

        writer.Finish(manifest);
    }

    /// <summary>
    /// Groups one output's recipes by the content of their blobs. The groups are in the order that their first recipes
    /// were planned.
    /// </summary>
    private static List<PlannedBlobs> DistinctBlobs(List<PlannedRecipe> recipes)
    {
        List<PlannedRecipe> withBlobs = [..recipes.Where(r => r.Recipe.ArchiveBytes > 0)];
        if (withBlobs.Count is 0) return [];

        // Reading the blobs of a large output takes a while, so only those that can match are hashed.
        HashSet<long> repeated =
        [
            ..withBlobs.GroupBy(r => r.Recipe.ArchiveBytes).Where(g => g.Count() > 1).Select(g => g.Key)
        ];

        List<PlannedBlobs> distinct = [];
        Dictionary<string, PlannedBlobs> byHash = [];
        foreach (PlannedRecipe recipe in withBlobs)
        {
            long length = recipe.Recipe.ArchiveBytes;
            string? hash = repeated.Contains(length) ? HashBlobs(recipe.PlannedOutput) : null;
            if (hash is not null && byHash.TryGetValue(hash, out PlannedBlobs? same))
            {
                same.Recipes.Add(recipe);
                continue;
            }

            // Blobs that differ a little can also differ in length, so the bytes they have in common are at most the
            // longer of the two lengths apart.
            long distance = distinct.Count is 0 ? 0 : Math.Max(distinct[^1].Length, length);
            PlannedBlobs blobs = new(recipe.PlannedOutput, [recipe], length, distance);
            distinct.Add(blobs);
            if (hash is not null) byHash[hash] = blobs;
        }

        return distinct;
    }

    private static string HashBlobs(PlannedOutput plan)
    {
        using HashingStream hashing = new(Stream.Null);
        WriteBlobs(plan, hashing, new byte[1 << 20]);
        return Convert.ToHexString(hashing.Hash());
    }

    /// <summary>
    /// The window for a section, at least <paramref name="window"/>: the smallest that lets zstd match every blob with
    /// the similar one that is up to the given distance before it. A distance over the largest automatic window is
    /// ignored, because even that window wouldn't reach.
    /// </summary>
    internal static int WindowFor(int window, IEnumerable<long> distances)
    {
        long farthest = distances.Where(d => d <= 1L << MAX_AUTOMATIC_WINDOW).DefaultIfEmpty().Max();
        while (1L << window < farthest) window++;

        return window;
    }

    private static void WriteBlobs(PlannedOutput plan, Stream archive, byte[] buffer)
    {
        using FileStream? target = plan.segments.Any(s => s?.Segment.Kind is SegmentKind.LITERAL) ? File.OpenRead(plan.target.full) : null;
        foreach (PlannedSegment planned in plan.segments.OfType<PlannedSegment>())
        {
            if (planned.Spool is not null)
            {
                using FileStream spool = File.OpenRead(planned.Spool);
                spool.CopyTo(archive);
            }
            else if (planned.Segment.Kind is SegmentKind.LITERAL)
            {
                target!.Position = planned.TargetOffset;
                for (long left = planned.Segment.Length; left > 0;)
                {
                    int n = target.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
                    if (n is 0) throw new EndOfStreamException(plan.target.full);

                    archive.Write(buffer, 0, n);
                    left -= n;
                }
            }
        }
    }

    private static void Report(StringBuilder report, string source, List<PlannedOutput> outputs)
    {
        static string Mb(long bytes) => $"{bytes / 1048576.0,10:F1} MB";

        List<PlannedOutput> same = [..outputs.Where(p => p.same is not null)];
        List<PlannedSegment> segments = [..outputs.SelectMany(p => p.segments.OfType<PlannedSegment>())];
        List<PlannedSegment> copies = [..segments.Where(s => s.Segment.Kind == SegmentKind.COPY)];
        List<PlannedSegment> diffs = [..segments.Where(s => s.Segment.Kind == SegmentKind.BS_DIFF)];
        List<PlannedSegment> literals = [..segments.Where(s => s.Segment.Kind == SegmentKind.LITERAL)];

        report.AppendLine($"== {source}: {outputs.Count} outputs planned");
        report.AppendLine($"  unchanged  {same.Count,7} files {Mb(same.Sum(p => p.target.size))}");
        report.AppendLine($"  copy       {copies.Count,7} runs  {Mb(copies.Sum(s => s.Segment.Length))}");
        report.AppendLine($"  bsdiff     {diffs.Count,7} runs  {Mb(diffs.Sum(s => s.Segment.Length))} -> ~{Mb(diffs.Sum(s => s.Estimate))}");
        report.AppendLine($"  literal    {literals.Count,7} runs  {Mb(literals.Sum(s => s.Segment.Length))} -> ~{Mb(literals.Sum(s => s.Estimate))}");
        report.AppendLine("  largest contributors (~compressed alone at level 3 / copied from stock / output size):");

        foreach (PlannedOutput plan in outputs.Where(p => p.same is null).OrderByDescending(p => p.segments.OfType<PlannedSegment>().Sum(s => s.Estimate)).Take(40))
        {
            long bytes = plan.segments.OfType<PlannedSegment>().Sum(s => s.Estimate);
            long copied = plan.segments.Where(s => s?.Segment.Kind is SegmentKind.COPY).Sum(s => s!.Segment.Length);
            string kind = plan.reference is null ? "new" : "diff";
            report.AppendLine($"    {Mb(bytes)} / {Mb(copied)} / {Mb(plan.target.size)}  {kind,-4} {plan.target.relative}");
        }
    }

    /// <param name="inBundle">
    /// True for a file that was extracted from a UnityFS bundle.
    /// </param>
    private sealed class FileEntry(
        string relative, string full, long size, int component, bool inBundle = false)
    {
        public readonly int component = component;
        public readonly bool inBundle = inBundle;
        private readonly Lazy<string> hash = new(() => PatchApplier.Sha256Hex(full));
        public readonly string relative = relative, full = full;
        public readonly long size = size;
        public string Hash => this.hash.Value;
    }

    private sealed record SourceInstall(string Id, List<FileEntry> Files);

    /// <summary>
    /// The files that were extracted from a bundle, and the bundle's <see
    /// cref="BundleFile.Layout"/>.
    /// </summary>
    private sealed record ExtractedBundle(BundleLayout? BundleLayout, List<(string Name, string Full, long Size)> Entries);

    /// <summary>
    /// Extracts bundles into <paramref name="directory"/>, once for each
    /// distinct bundle.
    /// </summary>
    private sealed class BundleCache(string directory, ILogger logger)
    {
        private static readonly ExtractedBundle None = new(null, []);
        private readonly ConcurrentDictionary<string, Lazy<ExtractedBundle>> bundles = new();

        // Keyed by hash, because several source installs and the build often
        // contain the same bundle.
        public ExtractedBundle Extract(FileEntry bundle)
        {
            Lazy<ExtractedBundle> extracted = this.bundles.GetOrAdd(
                bundle.Hash,
                hash => new Lazy<ExtractedBundle>(
                    () => Unpack(bundle, Path.Combine(directory, hash))));
            return extracted.Value;
        }

        private ExtractedBundle Unpack(FileEntry bundle, string into)
        {
            try
            {
                using BundleFile? unity = BundleFile.Open(bundle.full);
                if (unity is null)
                {
                    return None;
                }

                Directory.CreateDirectory(into);
                List<(string, string, long)> entries = [];
                Dictionary<string, Stream> outputs = new(StringComparer.Ordinal);
                try
                {
                    // Entry names can contain '/' and characters that file
                    // names can't, so each extracted file is named after its
                    // position in the bundle.
                    foreach ((string name, long size) in unity.Entries)
                    {
                        string full = Path.Combine(
                            into, entries.Count.ToString(CultureInfo.InvariantCulture));
                        outputs[name] = File.Create(full);
                        entries.Add((name, full, size));
                    }

                    unity.Extract(outputs);
                }
                finally
                {
                    foreach (Stream output in outputs.Values)
                    {
                        output.Dispose();
                    }
                }

                return new ExtractedBundle(unity.Layout, entries);
            }
            catch (InvalidDataException e)
            {
                logger.LogWarning(e, "Not reading {BundleRelative:l} as a bundle", bundle.relative);
                return None;
            }
        }
    }

    /// <summary>
    /// A segment plus where its bytes come from: <see cref="Source"/> is the stock file a copy or bsdiff reads; literal
    /// bytes are read from the target file at the segment's position and bsdiff blobs from a spool file.
    /// </summary>
    private sealed record PlannedSegment(Segment Segment, long TargetOffset, FileEntry? Source = null, string? Spool = null, long Estimate = 0);

    private sealed class PlannedOutput(FileEntry target)
    {
        public readonly FileEntry target = target;
        public FileEntry? reference;
        public FileEntry? same;
        public PlannedSegment?[] segments = [];
    }

    /// <summary>
    /// The gaps of one target window, each filling slot <c>Slot</c> of the output's segments.
    /// </summary>
    private sealed record DiffJob(PlannedOutput Output, List<(int Slot, long Offset, int Length)> Gaps, long RefOffset, int RefLength)
    {
        public long GapBytes => this.Gaps.Sum(g => (long)g.Length);
    }

    /// <summary>
    /// A recipe, the plan that has its blobs, and the source that it was planned for.
    /// </summary>
    private sealed record PlannedRecipe(Recipe Recipe, PlannedOutput PlannedOutput, string Source);

    /// <summary>
    /// Blobs that one or more recipes for the same output read. <see cref="Distance"/> is how far back the output's
    /// previous blobs can be, or 0 for the first ones.
    /// </summary>
    private sealed record PlannedBlobs(PlannedOutput Output, List<PlannedRecipe> Recipes, long Length, long Distance);

    /// <summary>
    /// One worker's buffers for a reference window of up to the given length.
    /// </summary>
    private sealed class DiffWorkspace(int capacity)
    {
        public readonly int[] prefixes = GC.AllocateUninitializedArray<int>(BsDiff.PREFIX_INDEX_LENGTH);
        public readonly byte[] reference = GC.AllocateUninitializedArray<byte>(capacity);
        public readonly int[] suffixes = GC.AllocateUninitializedArray<int>(capacity + 1);
        public readonly ushort[] symbols = GC.AllocateUninitializedArray<ushort>(capacity + 1);
    }
}
