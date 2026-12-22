using System.Diagnostics.CodeAnalysis;
using KSP.Retooled.Launcher.Common.Exceptions;
using KSP.Retooled.Launcher.Releases.GitHub.Models;
using Octokit;

namespace KSP.Retooled.Launcher.Releases.GitHub;

/// <summary>
/// Octokit powered GitHub release source
/// </summary>
/// <param name="client">GitHub client</param>
/// <param name="channel">Release channel</param>
public sealed class GitHubReleaseSource(IGitHubClient client, IGitHubDownloadClient downloadClient, ReleaseChannel channel) : IReleaseSource
{
    /// <summary>
    /// Default API options
    /// </summary>
    private static readonly ApiOptions Options = new() { PageCount = 2, PageSize = 100 };

    /// <summary>
    /// GitHub API connection
    /// </summary>
    private IApiConnection ApiConnection { get; } = new ApiConnection(client.Connection);

    /// <summary>
    /// Download client
    /// </summary>
    private IGitHubDownloadClient DownloadClient { get; } = downloadClient;

    /// <summary>
    /// Release channel to fetch from
    /// </summary>
    public ReleaseChannel Channel { get; } = channel;

    /// <inheritdoc />
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(GitHubRelease))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(GitHubReleaseAsset))]
    public async Task<IReadOnlyList<Release>> GetReleasesAsync(CancellationToken cancellation = default)
    {
        if (!this.Channel.IsValidRepository)
        {
            throw new LauncherException($"'{this.Channel}' is not a GitHub repository (owner/name)");
        }

        IReadOnlyList<GitHubRelease> githubReleases;
        try
        {
            // Mostly copied from https://github.com/octokit/octokit.net/blob/main/Octokit/Clients/ReleasesClient.cs
            Uri endpoint = ApiUrls.Releases(this.Channel.Owner, this.Channel.Name);
            githubReleases = await this.ApiConnection.GetAll<GitHubRelease>(endpoint, null, AcceptHeaders.StableVersion, Options).ConfigureAwait(false);
        }
        catch (RateLimitExceededException e)
        {
            throw new LauncherException($"GitHub's rate limit was reached, try again after {e.Reset:u}", e);
        }
        catch (AbuseException e)
        {
            throw new LauncherException($"GitHub's API abuse limits triggered, try again in {e.RetryAfterSeconds ?? 60} seconds", e);
        }
        catch (ApiException e)
        {
            throw new LauncherException($"GitHub returned HTTP {(int)e.StatusCode} for {this.Channel.Repository}: {e.Message}", e);
        }

        return ConvertToLauncherRelease(githubReleases);
    }

    /// <inheritdoc />
    public IEnumerable<HttpRequestMessage> AssetRequests(Release release, ReleaseAsset asset)
    {
        // TODO csavard: rework the entire download pipeline so that we don't need to do this
        HttpRequestMessage request = this.DownloadClient.DownloadAssetAsync(this.Channel.Owner, this.Channel.Name, asset.ID).GetAwaiter().GetResult();
        request.RequestUri = new Uri(this.ApiConnection.Connection.BaseAddress, request.RequestUri!);
        yield return request;
    }

    /// <summary>
    /// Converts a list of <see cref="GitHubRelease"/> into a list of <see cref="Release"/>
    /// </summary>
    /// <param name="githubReleases">Releases to convert</param>
    /// <returns>A new list containing the converted releases</returns>
    private IReadOnlyList<Release> ConvertToLauncherRelease(IReadOnlyList<GitHubRelease> githubReleases)
    {
        List<Release> releases = new(githubReleases.Count);
        foreach (GitHubRelease githubRelease in githubReleases)
        {
            if (githubRelease.Draft) continue;

            ReleaseAsset[] assets = githubRelease.Assets is not null
                                        ? [..githubRelease.Assets.Select(a => new ReleaseAsset(a.Name!, a.Size, a.BrowserDownloadUrl!, a.Url!, a.Digest, a.Id))]
                                        : [];
            Release release = new(githubRelease.TagName!,
                                  githubRelease.Name ?? string.Empty,
                                  githubRelease.Prerelease,
                                  githubRelease.PublishedAt ?? githubRelease.CreatedAt,
                                  githubRelease.Body ?? string.Empty,
                                  githubRelease.HtmlUrl!,
                                  assets)
            {
                Channel = this.Channel
            };
            releases.Add(release);
        }

        return releases;
    }
}
