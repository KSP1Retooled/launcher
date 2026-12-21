using JetBrains.Annotations;
using Refit;

namespace KSP.Retooled.Launcher.Releases.Octokit;

/// <summary>
/// GitHub download client interface
/// </summary>
[PublicAPI]
public interface IOctokitDownloadClient
{
    // TODO csavard: change these two to return a Task<Stream>

    /// <summary>
    /// Downloads an asset from GitHub
    /// </summary>
    /// <param name="owner">The repository owner</param>
    /// <param name="name">The repository name</param>
    /// <param name="assetID">The asset ID to download</param>
    /// <param name="token">Cancellation token</param>
    /// <returns>A stream which downloads the asset from GitHub</returns>
    [Get("/repos/{owner}/{name}/releases/assets/{assetID}"), Headers("Accept: application/octet-stream")]
    Task<HttpRequestMessage> DownloadAssetAsync(string owner, string name, long assetID, CancellationToken token = default);

    /// <summary>
    /// Downloads an asset from GitHub
    /// </summary>
    /// <param name="repoID">The repository ID</param>
    /// <param name="assetID">The asset ID to download</param>
    /// <param name="token">Cancellation token</param>
    /// <returns>A stream which downloads the asset from GitHub</returns>
    [Get("/repositories/{repoID}/releases/assets/{assetID}"), Headers("Accept: application/octet-stream")]
    Task<HttpRequestMessage> DownloadAssetAsync(long repoID, long assetID, CancellationToken token = default);
}
