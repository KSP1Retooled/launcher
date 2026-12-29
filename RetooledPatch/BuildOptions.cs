using KSP.Retooled.Launcher.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace KSP.Retooled.Patch;

public sealed class BuildOptions
{
    public const int DEFAULT_LEVEL = 19;

    /// <summary>
    /// 512 MB. The data for <c>resources.assets</c> is about 280 MB, and zstd can only remove the parts that two sources
    /// have in common if the window is larger than that.
    /// </summary>
    public const int DEFAULT_WINDOW = 29;

    public required IReadOnlyList<BuildSource> Sources { get; init; }

    /// <summary>
    /// The retooled release build every source is patched into.
    /// </summary>
    public required string Target { get; init; }

    /// <summary>
    /// The patch file to write.
    /// </summary>
    public required string Output { get; init; }

    /// <summary>
    /// <c>windows</c>, <c>linux</c> or <c>macos</c>; detected from the target's player when null.
    /// </summary>
    public Platform? Platform { get; init; }

    public int Jobs { get; init; } = PatchBuilder.DefaultJobs;

    public int Level { get; init; } = DEFAULT_LEVEL;

    public int Window { get; init; } = DEFAULT_WINDOW;

    /// <summary>
    /// Install-relative patterns ('*' spans directories) left out of every tree, on top of the defaults.
    /// </summary>
    public IReadOnlyList<string> Excludes { get; init; } = [];

    /// <summary>
    /// Patterns left out of the target only.
    /// </summary>
    public IReadOnlyList<string> TargetExcludes { get; init; } = [];

    /// <summary>
    /// Install-relative files and directories left out of every tree, which a side-by-side apply copies from the install.
    /// </summary>
    public IReadOnlyList<string> CopiedPaths { get; init; } = [];

    /// <summary>
    /// A limit on the number of bytes that the copy matcher will read through
    /// one span.
    /// </summary>
    // Exposed for testing, otherwise we would just set to 1GB.
    internal long CopyMatchWindow { get; init; } = 1L << 30;

    public ILogger Logger { get; init; } = NullLogger<BuildOptions>.Instance;
}
