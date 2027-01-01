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
    /// <summary>
    /// HTTP client instance
    /// </summary>
    HttpClient Client { get; }

    /// <summary>
    /// Gets a releases page from GitCode
    /// </summary>
    /// <param name="owner">Repository owner</param>
    /// <param name="name">Repository name</param>
    /// <param name="page">Page number to fetch</param>
    /// <param name="perPage">Amount to fetch per page, defaults to 20, max 100</param>
    /// <param name="token">Cancellation token</param>
    /// <returns>The contents of a release page</returns>
    [Get("/repos/{owner}/{name}/releases"), Headers("Accept: application/json")]
    Task<IApiResponse<ImmutableArray<GitCodeRelease>>> GetReleasesAsync(string owner, string name, [Query] int page = 1, [Query(Name = "per_page")] int perPage = 20, CancellationToken token = default);

    /// <summary>
    /// Downloads an asset from GitHub
    /// </summary>
    /// <param name="owner">The repository owner</param>
    /// <param name="name">The repository name</param>
    /// <param name="tag">The releas tag to download from</param>
    /// <param name="fileName">The file name to download</param>
    /// <param name="token">Cancellation token</param>
    /// <returns>A stream which downloads the asset from GitCode</returns>
    [Get("/repos/{owner}/{name}/releases/{tag}/attach_files/{fileName}/download"), Headers("Accept: application/octet-stream")]
    Task<HttpRequestMessage> DownloadAssetAsync(string owner, string name, string tag, string fileName, CancellationToken token = default);
}
