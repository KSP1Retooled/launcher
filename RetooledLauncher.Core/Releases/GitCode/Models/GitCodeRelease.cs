using JetBrains.Annotations;

namespace KSP.Retooled.Launcher.Releases.GitCode.Models;

[PublicAPI]
public sealed class GitCodeRelease
{
    public required string TagName { get; init; }

    public string? TargetComittish { get; init; }

    public bool Prerelease { get; init; }

    public string? Name { get; init; }

    public string? Body { get; init; }

    public GitCodeAuthor? Author { get; init; }

    public DateTimeOffset? CreatedAt { get; init; }

    public GitCodeReleaseAsset[] Assets { get; init; } = [];

    public string? ReleaseStatus { get; init; }
}
