using JetBrains.Annotations;

namespace KSP.Retooled.Launcher.Releases.GitCode.Models;

[PublicAPI]
public sealed class GitCodeAuthor
{
    public long Id { get; init; }

    public string? Login { get; init; }

    public string? Name { get; init; }

    public Uri? AvatarUrl { get; init; }

    public Uri? HtmlUrl { get; init; }

    public string? Type { get; init; }

    public Uri? Url { get; init; }
}
