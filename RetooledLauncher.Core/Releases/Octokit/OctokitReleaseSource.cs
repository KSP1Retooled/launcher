using KSP.Retooled.Launcher.Common.Exceptions;
using KSP.Retooled.Launcher.Utils;
using Octokit;

namespace KSP.Retooled.Launcher.Releases.Octokit;

public class OctokitReleaseSource(IGitHubClient client, ReleaseChannel channel) : IReleaseSource
{
    private static readonly ApiOptions Options = new() { PageCount = 10, PageSize = 100 };

    private IGitHubClient Client { get; } = client;

    private IApiConnection ApiConnection { get; } = new ApiConnection(client.Connection);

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
            octokitReleases = await GetAll().ConfigureAwait(false);
        }
        catch (RateLimitExceededException e)
        {
            throw new LauncherException($"GitHub's rate limit was reached, try again after {e.Reset:U}", e);
        }
        catch (AbuseException e)
        {
            throw new LauncherException($"GitHub's API abuse limits triggered, try again in {e.RetryAfterSeconds ?? 60} seconds", e);
        }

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

    /// <inheritdoc />
    public IEnumerable<HttpRequestMessage> AssetRequests(Release release, ReleaseAsset asset)
    {
        yield break;
    }

    // Mostly copied from https://github.com/octokit/octokit.net/blob/main/Octokit/Clients/ReleasesClient.cs
    private Task<IReadOnlyList<OctokitRelease>> GetAll()
    {
        Uri endpoint = this.Channel.ID is not null
                           ? ApiUrls.Releases(this.Channel.ID.Value)
                           : ApiUrls.Releases(this.Channel.Owner, this.Channel.Name);
        return this.ApiConnection.GetAll<OctokitRelease>(endpoint, null, AcceptHeaders.StableVersion, Options);
    }

    /// <summary>
    /// GitHub (and GitCode) report digests as <c>sha256:&lt;hex&gt;</c>.
    /// </summary>
    private static string? Sha256(string? digest) => digest is not null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
                                                         ? digest[7..].ToLowerOrdinal()
                                                         : null;
}
