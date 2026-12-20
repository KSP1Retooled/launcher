using KSP.Retooled.Launcher.Common.Exceptions;
using KSP.Retooled.Launcher.Utils;
using Octokit;

namespace KSP.Retooled.Launcher.Releases.Octokit;

/// <summary>
/// Octokit powered GitHub release source
/// </summary>
/// <param name="client">GitHub client</param>
/// <param name="channel">Release channel</param>
public class OctokitReleaseSource(IGitHubClient client, ReleaseChannel channel) : IReleaseSource
{
    /// <summary>
    /// Default API options
    /// </summary>
    private static readonly ApiOptions Options = new() { PageCount = 10, PageSize = 100 };

    /// <summary>
    /// GitHub API connection
    /// </summary>
    private IApiConnection ApiConnection { get; } = new ApiConnection(client.Connection);

    /// <summary>
    /// Release channel to fetch from
    /// </summary>
    private ReleaseChannel Channel { get; } = channel;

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
        yield break;
    }

    /// <summary>
    /// Converts a list of <see cref="OctokitRelease"/> into a list of <see cref="Release"/>
    /// </summary>
    /// <param name="octokitReleases">Releases to convert</param>
    /// <returns>A new list containing the converted releases</returns>
    private static IReadOnlyList<Release> ConvertToLauncherRelease(IReadOnlyList<OctokitRelease> octokitReleases)
    {
        List<Release> releases = new(octokitReleases.Count);
        foreach (OctokitRelease octokitRelease in octokitReleases)
        {
            ReleaseAsset[] assets =
            [
                ..octokitRelease.Assets?.Select(octokitAsset => new ReleaseAsset(octokitAsset.Name!,
                                                                                 octokitAsset.Size,
                                                                                 octokitAsset.BrowserDownloadUrl!,
                                                                                 octokitAsset.Url!,
                                                                                 Sha256(octokitAsset.Digest)))
               ?? []
            ];

            Release release = new(octokitRelease.TagName!,
                                  octokitRelease.Name ?? string.Empty,
                                  octokitRelease.Prerelease,
                                  octokitRelease.PublishedAt ?? octokitRelease.CreatedAt,
                                  octokitRelease.Body ?? string.Empty,
                                  octokitRelease.HtmlUrl!,
                                  assets);
            releases.Add(release);
        }

        return releases;
    }

    /// <summary>
    /// GitHub (and GitCode) report digests as <c>sha256:&lt;hex&gt;</c>.
    /// </summary>
    private static string? Sha256(string? digest) => digest is not null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
                                                         ? digest[7..].ToLowerOrdinal()
                                                         : null;
}
