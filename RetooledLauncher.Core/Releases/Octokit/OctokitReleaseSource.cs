using KSP.Retooled.Launcher.Common.Exceptions;
using KSP.Retooled.Launcher.Utils;
using Octokit;

namespace KSP.Retooled.Launcher.Releases.Octokit;

/// <summary>
/// Octokit powered GitHub release source
/// </summary>
/// <param name="client">GitHub client</param>
/// <param name="channel">Release channel</param>
public class OctokitReleaseSource(IGitHubClient client, IOctokitDownloadClient downloadClient, ReleaseChannel channel) : IReleaseSource
{
    /// <summary>
    /// Default API options
    /// </summary>
    private static readonly ApiOptions Options = new() { PageCount = 2, PageSize = 100 };

    /// <summary>
    /// GitHub API connection
    /// </summary>
    private IApiConnection ApiConnection { get; } = new ApiConnection(client.Connection);

    private IOctokitDownloadClient DownloadClient { get; } = downloadClient;

    /// <summary>
    /// Release channel to fetch from
    /// </summary>
    public ReleaseChannel Channel { get; } = channel;

    /// <inheritdoc />
    public async Task<IReadOnlyList<Release>> GetReleasesAsync(CancellationToken cancellation = default)
    {
        if (!this.Channel.IsValidRepository)
        {
            throw new LauncherException($"'{this.Channel}' is not a GitHub repository (owner/name)");
        }

        IReadOnlyList<OctokitRelease> octokitReleases;
        try
        {
            // Mostly copied from https://github.com/octokit/octokit.net/blob/main/Octokit/Clients/ReleasesClient.cs
            Uri endpoint = this.Channel.ID is not null
                               ? ApiUrls.Releases(this.Channel.ID.Value)
                               : ApiUrls.Releases(this.Channel.Owner, this.Channel.Name);
            octokitReleases = await this.ApiConnection.GetAll<OctokitRelease>(endpoint, null, AcceptHeaders.StableVersion, Options).ConfigureAwait(false);
        }
        catch (RateLimitExceededException e)
        {
            throw new LauncherException($"GitHub's rate limit was reached, try again after {e.Reset:U}", e);
        }
        catch (AbuseException e)
        {
            throw new LauncherException($"GitHub's API abuse limits triggered, try again in {e.RetryAfterSeconds ?? 60} seconds", e);
        }

        return ConvertToLauncherRelease(octokitReleases);
    }

    /// <inheritdoc />
    public IEnumerable<HttpRequestMessage> AssetRequests(Release release, ReleaseAsset asset)
    {
        Task<HttpRequestMessage> requestTask = this.Channel.ID is not null
                                                   ? this.DownloadClient.DownloadAssetAsync(this.Channel.ID.Value, asset.ID)
                                                   : this.DownloadClient.DownloadAssetAsync(this.Channel.Owner, this.Channel.Name, asset.ID);

        HttpRequestMessage request = requestTask.GetAwaiter().GetResult();
        request.RequestUri = new Uri(this.ApiConnection.Connection.BaseAddress, request.RequestUri!);
        yield return request;
    }

    /// <summary>
    /// Converts a list of <see cref="OctokitRelease"/> into a list of <see cref="Release"/>
    /// </summary>
    /// <param name="octokitReleases">Releases to convert</param>
    /// <returns>A new list containing the converted releases</returns>
    private IReadOnlyList<Release> ConvertToLauncherRelease(IReadOnlyList<OctokitRelease> octokitReleases)
    {
        List<Release> releases = new(octokitReleases.Count);
        foreach (OctokitRelease octokitRelease in octokitReleases)
        {
            if (octokitRelease.Draft) continue;

            ReleaseAsset[] assets = octokitRelease.Assets is not null
                                        ? [..octokitRelease.Assets.Select(a => new ReleaseAsset(a.Name!, a.Size, a.BrowserDownloadUrl!, a.Url!, a.Digest, a.Id))]
                                        : [];
            Release release = new(octokitRelease.TagName!,
                                  octokitRelease.Name ?? string.Empty,
                                  octokitRelease.Prerelease,
                                  octokitRelease.PublishedAt ?? octokitRelease.CreatedAt,
                                  octokitRelease.Body ?? string.Empty,
                                  octokitRelease.HtmlUrl!,
                                  assets)
            {
                Channel = this.Channel
            };
            releases.Add(release);
        }

        return releases;
    }
}
