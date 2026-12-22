using System.Collections.Immutable;
using JetBrains.Annotations;
using KSP.Retooled.Launcher.Releases.GitCode.Models;
using Refit;

namespace KSP.Retooled.Launcher.Releases.GitCode;

/// <summary>
/// GitCode API client
/// </summary>
[PublicAPI]
public interface IGitCodeClient
{
    [Get("/repos/{owner}/{repo}/releases"), Headers("Accept: application/json")]
    Task<ImmutableArray<GitCodeRelease>> GetReleases(string owner, string repo, int page = 1, [AliasAs("per_page")] int perPage = 20, CancellationToken token = default);

    [Get("/repos/{owner}/{repo}/releases/{tag}/attach_files/{fileName}/download"), Headers("Accept: application/octet-stream")]
    Task<HttpRequestMessage> DownloadAsset(string owner, string repo, string tag, string fileName, CancellationToken token = default);
}
