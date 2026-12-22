using JetBrains.Annotations;

namespace KSP.Retooled.Launcher.Releases.GitCode.Models;

[PublicAPI]
public sealed class GitCodeReleaseAsset
{
    public Uri? BrowserDownloadUrl { get; init; }

    public string? Name { get; init; }

    public string? Type { get; init; }

    public long Id { get; init; }

    public long Size { get; init; }

    public string? Digest { get; init; }
}
