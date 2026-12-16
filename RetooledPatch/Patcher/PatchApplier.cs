using System.Buffers;
using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using KSP.Retooled.Launcher.Common.Extensions;
using KSP.Retooled.Patch.Exceptions;
using KSP.Retooled.Patch.Install;
using KSP.Retooled.Patch.IO;
using KSP.Retooled.Patch.Models.Journal;
using KSP.Retooled.Patch.Models.Manifest;
using KSP.Retooled.Patch.UnityFS;
using KSP.Retooled.Patch.Utils;
using Microsoft.Extensions.Logging;
using Microsoft.Win32.SafeHandles;

namespace KSP.Retooled.Patch.Patcher;

/// <summary>
/// Applies a patch file to a stock install. Each output uses the first recipe whose stock files are all present with
/// the recorded content, and every such file is hash-checked before anything is written. An output the patch leaves
/// as stock reads nothing, so the install's copy stays as it is, whatever it holds, and may be missing. Side-by-side
/// writes the retooled install to a new directory. In-place builds every output in <c>.retooled/staging</c> first,
/// then records
/// the plan in the <see cref="InstallJournal"/>, moves each stock file it replaces or removes into
/// <c>.retooled/original</c> and the new file into place, so <see cref="PatchReverter"/> can restore the stock
/// install.
/// An in-place apply that throws leaves the install as it found it, unless undoing it failed too: the journal then
/// stays, for a revert to finish.
/// </summary>
public sealed class PatchApplier(PatchFile patch, string install)
{
    private const int COPY_BUFFER_SIZE = 1 << 20;
    private const int MAX_POOLED_BUFFER_SIZE = 1 << 30;

    private readonly string install = Path.TrimEndingDirectorySeparator(Path.GetFullPath(install));
    private readonly PatchManifest manifest = patch.Manifest;

    /// <summary>
    /// For each entry output, the rebuilt bundle output that the entry goes
    /// into.
    /// </summary>
    private readonly Dictionary<OutputFile, OutputFile> bundleOf = BundleOf(patch.Manifest);

    /// <summary>
    /// The recipe that <see cref="Check"/> chooses for a rebuilt bundle.
    /// </summary>
    private static readonly Recipe Rebuild = new();

    public InstallCheck Check(ApplyOptions? options = null) =>
        Check(options ?? new ApplyOptions(), null);

    /// <param name="options">The options of the check or apply.</param>
    /// <param name="extractTo">
    /// A directory to extract each bundle entry to as it is hashed, or null to
    /// only hash the entries.
    /// </param>
    // ReSharper disable once CognitiveComplexity
    private InstallCheck Check(ApplyOptions options, string? extractTo)
    {
        List<string> skipped = [];
        bool[] applicable = new bool[this.manifest.Components.Count];
        for (int c = 0; c < applicable.Length; c++)
        {
            Component component = this.manifest.Components[c];
            applicable[c] = component.Requires is null || Directory.Exists(Path.Combine(this.install, component.Requires));
            if (!applicable[c]) skipped.Add(component.Name);
        }

        if (InstallJournal.Exists(this.install))
        {
            return new InstallCheck { AlreadyPatched = true, SkippedComponents = skipped, Problems = ["already patched; revert it first"] };
        }

        List<int> outputs = [..Enumerable.Range(0, this.manifest.Outputs.Count).Where(i => applicable[this.manifest.Outputs[i].Component])];
        IEnumerable<int> changed = outputs.Where(i => !IsUnchanged(this.manifest.Outputs[i]));
        ConcurrentDictionary<string, string> extracted = new(StringComparer.Ordinal);
        Dictionary<string, string?> hashes = HashInputs(
            changed.SelectMany(i => this.manifest.Outputs[i].Recipes.SelectMany(r => r.Inputs())),
            options,
            extractTo,
            extracted);

        bool Matches(int source) => hashes[this.manifest.Sources[source].Path] == this.manifest.Sources[source].Sha256;

        Recipe?[] chosen = new Recipe?[this.manifest.Outputs.Count];
        SortedSet<string> problems = new(StringComparer.OrdinalIgnoreCase);
        foreach (int i in outputs)
        {
            List<Recipe> recipes = this.manifest.Outputs[i].Recipes;
            if (this.manifest.Outputs[i].Bundle is not null)
            {
                // A rebuilt bundle reads no stock files, only its entry
                // outputs.
                chosen[i] = Rebuild;
                continue;
            }

            if (IsUnchanged(this.manifest.Outputs[i]))
            {
                if (File.Exists(Path.Combine(this.install, this.manifest.Outputs[i].Path))) chosen[i] = recipes[0];
                continue;
            }

            chosen[i] = recipes.FirstOrDefault(r => r.Inputs().All(Matches));
            if (chosen[i] is not null) continue;

            Recipe? closest = recipes.MinBy(r => r.Inputs().Distinct().Count(s => !Matches(s)));
            foreach (int s in closest?.Inputs().Where(s => !Matches(s)) ?? [])
            {
                string path = this.manifest.Sources[s].Path;
                bool exists = File.Exists(Path.Combine(this.install, path))
                           || BundleFile.Split(this.install, path) is not null;
                problems.Add((exists ? "modified " : "missing  ") + path);
            }
        }

        HashSet<int> used = [..outputs.SelectMany(i => chosen[i]?.Inputs() ?? [])];
        string? variant = this.manifest.Variants.FirstOrDefault(v => used.IsSubsetOf(v.Files))?.Id;
        return new InstallCheck
        {
            Variant           = variant,
            Problems          = [..problems],
            SkippedComponents = skipped,
            chosen            = chosen,
            hashes            = hashes,
            extracted         = new Dictionary<string, string>(extracted, StringComparer.Ordinal)
        };
    }

    /// <summary>
    /// Whether every source install has this output, as stock at its own path. Such an output has that one recipe (a
    /// source without the file would have added another), so its source is in every variant and never tells them apart.
    /// </summary>
    private bool IsUnchanged(OutputFile output) => output.Recipes is [{ Same: { } same }]
                                                && this.manifest.Sources[same].Path == output.Path
                                                // the apply needs every entry
                                                // to rebuild its bundle
                                                && !this.bundleOf.ContainsKey(output);

    private static Dictionary<OutputFile, OutputFile> BundleOf(PatchManifest manifest)
    {
        Dictionary<string, OutputFile> byPath =
            manifest.Outputs.ToDictionary(o => o.Path, StringComparer.Ordinal);
        Dictionary<OutputFile, OutputFile> bundleOf = new();
        foreach (OutputFile bundle in manifest.Outputs.Where(o => o.Bundle is not null))
        {
            foreach (BundleEntry entry in bundle.Bundle!.Entries)
            {
                if (!byPath.TryGetValue($"{bundle.Path}/{entry.Name}", out OutputFile? output))
                {
                    throw new InvalidDataException(
                        $"bundle {bundle.Path} has no output for its entry {entry.Name}");
                }

                bundleOf[output] = bundle;
            }
        }

        return bundleOf;
    }

    /// <summary>
    /// Hashes the install's copy of every listed source path, skipping files whose size matches no source there.
    /// </summary>
    private Dictionary<string, string?> HashInputs(
        IEnumerable<int> sources,
        ApplyOptions options,
        string? extractTo,
        ConcurrentDictionary<string, string> extracted)
    {
        Dictionary<string, HashSet<long>> sizes = sources.Distinct()
                                                         .Select(s => this.manifest.Sources[s])
                                                         .GroupBy(s => s.Path, StringComparer.Ordinal)
                                                         .ToDictionary(g => g.Key, g => g.Select(s => s.Size).ToHashSet(), StringComparer.Ordinal);

        ConcurrentDictionary<string, string?> hashes = new(StringComparer.Ordinal);
        // All the entries of one bundle are a single work item, so that each
        // bundle is opened only once.
        Dictionary<string, List<string>> bundled = new(StringComparer.Ordinal);
        List<(string Path, long Size, List<string>? Entries)> work = [];
        foreach ((string path, HashSet<long> candidates) in sizes)
        {
            hashes[path] = null;
            FileInfo info = new(Path.Combine(this.install, path));
            if (info.Exists && candidates.Contains(info.Length))
            {
                work.Add((path, info.Length, null));
            }

            // With no file at the path, the path can still refer to a file
            // inside a bundle at one of its parent paths. That entry is hashed
            // uncompressed.
            else if (!info.Exists && BundleFile.Split(this.install, path) is var (bundle, _))
            {
                if (!bundled.TryGetValue(bundle, out List<string>? entries))
                {
                    bundled[bundle] = entries = [];
                    long length = new FileInfo(Path.Combine(this.install, bundle)).Length;
                    work.Add((bundle, length, entries));
                }

                entries.Add(path);
            }
        }

        long total = work.Sum(w => w.Size), done = 0;
        ParallelOptions parallel = new()
        {
            MaxDegreeOfParallelism = Environment.ProcessorCount,
            CancellationToken      = options.Cancellation
        };

        Parallel.ForEach(work.OrderByDescending(w => w.Size), parallel, w =>
        {
            if (w.Entries is null)
            {
                hashes[w.Path] = Sha256Hex(Path.Combine(this.install, w.Path));
            }
            else
            {
                HashBundleEntries(w.Path, w.Entries, sizes, hashes, extractTo, extracted);
            }

            long progress = Interlocked.Add(ref done, w.Size);
            options.Progress?.Report(new PatchProgress("verify", progress, total));
        });

        int files = work.Count(w => w.Entries is null);
        int entryCount = bundled.Values.Sum(e => e.Count);
        options.Logger.LogInformation("Hashed {Files} stock files and {EntryCount} entries of {BundledCount} bundles ({Total:F0} MB)", files, entryCount, bundled.Count, total / 1048576.0);
        return new Dictionary<string, string?>(hashes, StringComparer.Ordinal);
    }

    /// <summary>
    /// Hashes each listed <c>[path-to-bundle]/[path-in-bundle]</c> path whose
    /// uncompressed size matches a source, and extracts it into
    /// <paramref name="extractTo"/> if that isn't null. A path stays unhashed
    /// if the bundle has no such entry, or if the file can't be read as a
    /// bundle.
    /// </summary>
    private void HashBundleEntries(
        string bundlePath,
        List<string> paths,
        Dictionary<string, HashSet<long>> sizes,
        ConcurrentDictionary<string, string?> hashes,
        string? extractTo,
        ConcurrentDictionary<string, string> extracted)
    {
        List<(string Path, string? File, Stream Target, HashingStream Hashing)> wanted = [];
        Dictionary<string, Stream> outputs = new(StringComparer.Ordinal);
        try
        {
            using BundleFile? bundle = BundleFile.Open(Path.Combine(this.install, bundlePath));
            if (bundle is null)
            {
                return;
            }

            foreach (string path in paths)
            {
                string entry = path[(bundlePath.Length + 1)..];
                if (!bundle.TryGetSize(entry, out long size) || !sizes[path].Contains(size))
                {
                    continue;
                }

                // Reading a stock bundle can mean decompressing all of it, so
                // the entries are extracted now, while they're hashed, rather
                // than when the outputs are written. The apply then also uses
                // exactly the bytes that were hashed.
                string? file = extractTo is null
                    ? null
                    : Path.Combine(extractTo, Guid.NewGuid().ToString("N"));

                Stream target = file is null ? Stream.Null : File.Create(file);
                HashingStream hashing = new(target);
                wanted.Add((path, file, target, hashing));
                outputs[entry] = hashing;
            }

            bundle.Extract(outputs);
            foreach ((string path, string? file, _, HashingStream hashing) in wanted)
            {
                hashes[path] = Convert.ToHexStringLower(hashing.Hash());
                if (file is not null)
                {
                    extracted[path] = file;
                }
            }
        }
        catch (InvalidDataException) { }
        finally
        {
            foreach ((_, _, Stream target, HashingStream hashing) in wanted)
            {
                hashing.Dispose();
                target.Dispose();
            }
        }
    }

    // ReSharper disable once CognitiveComplexity
    public InstallCheck Apply(ApplyOptions options)
    {
        using ScratchDirectory extracted = ScratchDirectory.CreateTemp("retooled-apply-");
        InstallCheck check = Check(options, extracted.Path);
        if (check.AlreadyPatched) throw new PatchException($"{this.install} is already patched; revert it first");

        if (check.Problems.Count > 0)
        {
            throw new PatchException($"{this.install} does not match any stock KSP install this patch was built from ({PatchFile.Describe(this.manifest)}); "
                                   + $"{check.Problems.Count} files differ:\n  " + string.Join("\n  ", check.Problems));
        }

        foreach (string name in check.SkippedComponents)
        {
            options.Logger.LogInformation("Skip {Name:l}: not installed", name);
        }

        options.Logger.LogInformation("Install matches {Source:l}", check.Variant ?? "a mix of the known sources");

        bool inPlace = options.OutputDirectory is null;
        // read before the build's buildID file replaces the stock one
        string? language = inPlace ? BuildIdFile.Find(this.install, "language") : null;
        string root = inPlace ? Path.Combine(this.install, InstallJournal.STAGING_DIRECTORY) : PrepareOutput(options.OutputDirectory!);
        // there's no journal, or Check would have refused, so whatever an earlier apply left here is scratch
        string scratch = Path.Combine(this.install, InstallJournal.DIRECTORY);
        if (inPlace && Directory.Exists(scratch)) Directory.Delete(scratch, true);

        List<OutputFile> staged;
        try
        {
            staged = WriteOutputs(check, root, inPlace, extracted.Path, options);

            // Rebuilding bundles at the end of WriteOutputs can take minutes,
            // and nothing can be cancelled once the commit starts.
            options.Cancellation.ThrowIfCancellationRequested();
        }
        catch when (inPlace)
        {
            InstallJournal.DeleteScratch(this.install);
            throw;
        }

        List<Component> components = [..this.manifest.Components.Where(c => !check.SkippedComponents.Contains(c.Name))];
        if (inPlace)
        {
            InstallJournal journal = new()
            {
                Platform = this.manifest.Platform,
                Variant  = check.Variant,
                Patch    = Path.GetFileName(patch.FilePath),
                Applied  = DateTime.UtcNow
            };

            new InstallCommit(this.install, journal, check.hashes, options.Logger, options.BeforeMove).Run(root, staged,
                                                                                                        components.SelectMany(c => c.Remove), components.SelectMany(c => c.Directories), language);
        }
        else
        {
            foreach (string directory in components.SelectMany(c => c.Directories))
            {
                Directory.CreateDirectory(Path.Combine(root, directory));
            }

            foreach (string path in this.manifest.CopiedPaths)
            {
                CopyFromInstall(path, root);
            }
        }

        if (inPlace)
        {
            options.Logger.LogInformation("Patched {Install:l} in place", this.install);
        }
        else
        {
            options.Logger.LogInformation("Wrote {Root:l}", root);
        }

        return check;
    }

    private string PrepareOutput(string directory)
    {
        string full = Path.GetFullPath(directory);
        string relative = Path.GetRelativePath(this.install, full);
        if (relative is "." || (!relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative)))
        {
            throw new PatchException($"output {full} must be outside the install {this.install}");
        }

        if (Directory.Exists(full) && Directory.EnumerateFileSystemEntries(full).Any())
        {
            throw new PatchException($"output {full} is not empty");
        }

        Directory.CreateDirectory(full);
        return full;
    }

    /// <summary>
    /// Links the install's file or directory, whatever it holds, into <paramref name="root"/>, if it has one.
    /// </summary>
    private void CopyFromInstall(string path, string root)
    {
        string from = Path.Combine(this.install, path);
        if (File.Exists(from)) FileClone.LinkOrCopy(from, Destination(root, path));
        if (!Directory.Exists(from)) return;

        Directory.CreateDirectory(Path.Combine(root, path));
        foreach (string sub in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Combine(root, Path.GetRelativePath(this.install, sub)));
        }

        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            FileClone.LinkOrCopy(file, Path.Combine(root, Path.GetRelativePath(this.install, file)));
        }
    }

    /// <summary>
    /// Writes every chosen output under <paramref name="root"/>; returns the staged outputs (in-place skips unchanged
    /// same-path files).
    /// </summary>
    // ReSharper disable once CognitiveComplexity
    private List<OutputFile> WriteOutputs(
        InstallCheck check, string root, bool inPlace, string scratch, ApplyOptions options)
    {
        Dictionary<int, SafeFileHandle> handles = new();
        Dictionary<int, SectionReader> sections = new();
        // Maps each entry output of a rebuilt bundle to the file that holds the
        // entry's bytes.
        Dictionary<string, string> entryFiles = new(StringComparer.Ordinal);
        try
        {
            // Check extracted every bundle entry whose hash matched a source,
            // so any source that it didn't extract is an ordinary file.
            string SourcePath(int source)
            {
                string path = this.manifest.Sources[source].Path;
                if (check.extracted.TryGetValue(path, out string? file))
                {
                    return file;
                }

                return Path.Combine(this.install, path);
            }

            SafeFileHandle Handle(int source)
            {
                if (!handles.TryGetValue(source, out SafeFileHandle? handle))
                {
                    handles[source] = handle = File.OpenHandle(SourcePath(source));
                }

                return handle;
            }

            List<OutputFile> staged = [], rebuilt = [];
            int linked = 0, written = 0;
            long total = this.manifest.Outputs.Where((_, i) => check.chosen[i] is not null).Sum(o => o.Size), done = 0;
            for (int i = 0; i < this.manifest.Outputs.Count; i++)
            {
                if (check.chosen[i] is not { } recipe) continue;

                options.Cancellation.ThrowIfCancellationRequested();
                OutputFile output = this.manifest.Outputs[i];
                bool entry = this.bundleOf.ContainsKey(output);
                if (output.Bundle is not null)
                {
                    // The bundle is sorted before its entries, so the apply
                    // rebuilds it after this loop, once it has written all of
                    // the entries.
                    rebuilt.Add(output);
                }
                else if (recipe.Same is { } same)
                {
                    string source = this.manifest.Sources[same].Path;
                    if (entry)
                    {
                        entryFiles[output.Path] = SourcePath(same);
                    }
                    else if (!(inPlace && source == output.Path))
                    {
                        string destination = Destination(root, output.Path);
                        if (inPlace)
                        {
                            File.Copy(SourcePath(same), destination);
                        }
                        else
                        {
                            FileClone.LinkOrCopy(SourcePath(same), destination);
                        }

                        if (inPlace) staged.Add(output);
                    }

                    linked++;
                }
                else
                {
                    SectionReader? section = null;
                    if (recipe.Section is { } index && !sections.TryGetValue(index, out section))
                    {
                        sections[index] = section = patch.OpenSection(index);
                    }

                    section?.SkipTo(recipe.Offset ?? 0);
                    string name = $"output-{i.ToString(CultureInfo.InvariantCulture)}";
                    string destination = entry
                        ? Path.Combine(scratch, name)
                        : Destination(root, output.Path);
                    using (FileStream file = new(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20))
                    using (HashingStream hashing = new(file))
                    {
                        foreach (Segment segment in recipe.Segments ?? [])
                        {
                            WriteSegment(segment, section, Handle, hashing, ArrayPool<byte>.Shared);
                        }

                        if (hashing.Length != output.Size || Convert.ToHexStringLower(hashing.Hash()) != output.Sha256)
                        {
                            throw new PatchException($"{output.Path}: patched content does not match the manifest hash");
                        }
                    }

                    if (entry)
                    {
                        entryFiles[output.Path] = destination;
                    }
                    else
                    {
                        if (output.Executable)
                        {
                            MarkExecutable(destination);
                        }

                        if (inPlace)
                        {
                            staged.Add(output);
                        }
                    }

                    written++;
                }

                options.Progress?.Report(new PatchProgress("write", done += output.Size, total));
            }

            foreach (OutputFile bundle in rebuilt)
            {
                options.Cancellation.ThrowIfCancellationRequested();
                BundleWriter.Write(
                    Destination(root, bundle.Path),
                    bundle.Bundle!,
                    name => entryFiles[$"{bundle.Path}/{name}"]);

                if (inPlace)
                {
                    staged.Add(bundle);
                }
            }

            options.Logger.LogInformation("{Written} files patched, {Linked} unchanged, {RebuiltCount} bundles rebuilt", written, linked, rebuilt.Count);
            return staged;
        }
        finally
        {
            foreach (SafeFileHandle handle in handles.Values)
            {
                handle.Dispose();
            }

            foreach (SectionReader section in sections.Values)
            {
                section.Dispose();
            }
        }
    }

    private static void WriteSegment(
        Segment segment,
        SectionReader? section,
        Func<int, SafeFileHandle> handle,
        Stream output,
        ArrayPool<byte> pool)
    {
        if (segment.ArchiveBytes > 0 && section is null)
            throw new InvalidDataException("a recipe with blobs has no section");

        switch (segment.Kind)
        {
            case SegmentKind.COPY:
                CopyRange(
                    handle(segment.File!.Value),
                    segment.Offset!.Value,
                    segment.Length,
                    output,
                    pool);
                break;

            case SegmentKind.LITERAL:
                WriteLiteral(segment, section!, output, pool);
                break;

            case SegmentKind.BS_DIFF:
                WriteBsDiff(segment, section!, handle, output, pool);
                break;

            default:
                throw new InvalidDataException($"unknown segment kind {segment.Kind}");
        }
    }

    private static void WriteLiteral(
        Segment segment,
        SectionReader section,
        Stream output,
        ArrayPool<byte> pool)
    {
        using FromArrayPool<byte> rented = pool.RentTracked(COPY_BUFFER_SIZE);
        Span<byte> buffer = rented.AsSpan;

        for (long left = segment.Length; left > 0;)
        {
            int n = (int)Math.Min(buffer.Length, left);
            section.Read(buffer[..n]);
            output.Write(buffer[..n]);
            left -= n;
        }
    }

    private static void WriteBsDiff(
        Segment segment,
        SectionReader section,
        Func<int, SafeFileHandle> handle,
        Stream output,
        ArrayPool<byte> pool)
    {
        int referenceLength = (int)segment.Refs!.Sum(r => r.Length);
        using FromArrayPool<byte> rentedReference = pool.RentTracked(referenceLength);
        Span<byte> reference = rentedReference.AsSpan;
        int at = 0;
        foreach (Extent extent in segment.Refs!)
        {
            int length = (int)extent.Length;
            ReadExactly(handle(extent.File), extent.Offset, reference.Slice(at, length));
            at += length;
        }

        int patchLength = (int)segment.Blob!.Value;
        using FromArrayPool<byte> rentedPatch = pool.RentTracked(patchLength);
        Span<byte> patch = rentedPatch.AsSpan;
        section.Read(patch);

        long before = output.Position;
        BsPatch.Apply(reference, patch, output);
        long produced = output.Position - before;
        if (produced != segment.Length)
        {
            throw new PatchException(
                $"bsdiff segment produced {produced} bytes, expected {segment.Length}");
        }
    }

    private static string Destination(string root, string path)
    {
        string full = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        return full;
    }

    private static void CopyRange(
        SafeFileHandle source,
        long offset,
        long length,
        Stream output,
        ArrayPool<byte> pool)
    {
        using FromArrayPool<byte> rented = pool.RentTracked(COPY_BUFFER_SIZE);
        Span<byte> buffer = rented.AsSpan;

        while (length > 0)
        {
            int n = (int)Math.Min(buffer.Length, length);
            ReadExactly(source, offset, buffer[..n]);
            output.Write(buffer[..n]);
            offset += n;
            length -= n;
        }
    }

    private static void ReadExactly(SafeFileHandle source, long offset, Span<byte> destination)
    {
        while (!destination.IsEmpty)
        {
            int n = RandomAccess.Read(source, destination, offset);
            if (n is 0)
                throw new EndOfStreamException("stock file is shorter than its manifest entry");

            destination = destination[n..];
            offset += n;
        }
    }

    private static void MarkExecutable(string path)
    {
        if (OperatingSystem.IsWindows()) return;

        File.SetUnixFileMode(path, File.GetUnixFileMode(path)
                                 | UnixFileMode.UserExecute
                                 | UnixFileMode.GroupExecute
                                 | UnixFileMode.OtherExecute);
    }

    public static string Sha256Hex(string path)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }
}
