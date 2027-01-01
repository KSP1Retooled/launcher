using System.Collections.Immutable;
using KSP.Retooled.Launcher.Common.Exceptions;
using KSP.Retooled.Launcher.Releases.GitCode.Models;
using KSP.Retooled.Launcher.Settings;
using Refit;

namespace KSP.Retooled.Launcher.Releases.GitCode;

/// <summary>
/// Lists the releases of a GitCode (gitcode.com) repository that mirrors a GitHub one. Its API answers anonymously in
/// much the same shape as GitHub's. The releases carry <paramref name="mirroredChannel"/>, the GitHub channel they mirror, so
/// a patch installed from either is the same release to the launcher.
/// </summary>
/// <param name="mirroredChannel">The GitHub release channel this GitCode release source is mirroring</param>
public sealed class GitCodeReleaseSource(IGitCodeClient gitcodeClient, ReleaseChannel mirroredChannel) : IReleaseSource
{
    private const int MAX_PAGES = 10;
    private const int PER_PAGE = 100;

    private ReleaseChannel MirroredChannel { get; } = mirroredChannel;

    private ReleaseChannel Channel { get; } = mirroredChannel.Mirror ?? throw new InvalidOperationException("GitCode release source requires a valid mirror channel");

    public string Repository { get; } = mirroredChannel.Mirror.Repository;

    private IGitCodeClient GitCodeClient { get; } = gitcodeClient;

    public async Task<IReadOnlyList<Release>> GetReleasesAsync(CancellationToken cancellation = default)
    {
        if (!this.Channel.IsValidRepository)
        {
            throw new LauncherException($"'{this.Channel}' is not a GitCode repository (owner/name)");
        }

        int totalPages = 0;
        PagedEnumerable<IApiResponse<ImmutableArray<GitCodeRelease>>, GitCodeRelease> pagedReleases = PagedEnumerable.Create((int?)1,
            (page, token) => this.GitCodeClient.GetReleasesAsync(this.Channel.Owner, this.Channel.Name, page!.Value, PER_PAGE, token),
            response => response.Content,
            (response, currentPage) =>
            {
                if (totalPages is 0)
                {
                    totalPages = response.Headers?.TryGetValues("total_page", out IEnumerable<string>? values) is true
                              && int.TryParse(values.FirstOrDefault(), out int parsedTotalPages)
                                     ? parsedTotalPages
                                     : 1;
                }

                return PageContinuation.To(currentPage < totalPages ? currentPage + 1 : null);
            });

        try
        {
            List<Release> releases = new(PER_PAGE);
            await foreach (GitCodeRelease gitcodeRelease in pagedReleases.WithMaxPages(MAX_PAGES)
                                                                  .WithCancellation(cancellation)
                                                                  .ConfigureAwait(false))
            {
                releases.Add(ConvertToLauncherRelease(gitcodeRelease));
            }

            return releases;
        }
        catch (ApiException e)
        {
            throw new LauncherException($"GitCode returned HTTP {(int)e.StatusCode} for {this.Channel.Repository}: {e.Message}", e);
        }

    }

    public IEnumerable<HttpRequestMessage> AssetRequests(Release release, ReleaseAsset asset)
    {
        // TODO csavard: rework the entire download pipeline so that we don't need to do this
        HttpRequestMessage request = this.GitCodeClient.DownloadAssetAsync(this.Channel.Owner, this.Channel.Name, release.Tag, asset.Name).GetAwaiter().GetResult();
        request.RequestUri = new Uri(this.GitCodeClient.Client.BaseAddress!, request.RequestUri!);
        yield return request;
    }

    /// <summary>
    /// Converts a <see cref="GitCodeRelease"/> into a <see cref="Release"/>
    /// </summary>
    /// <param name="gitcodeRelease">Release to convert</param>
    /// <returns>A new list containing the converted releases</returns>
    private Release ConvertToLauncherRelease(GitCodeRelease gitcodeRelease)
    {
        ReleaseAsset[] assets =
        [
            ..gitcodeRelease.Assets
                            .Where(a => a.Type is "attach")
                            .Select(a => new ReleaseAsset(a.Name!, a.Size, a.Digest, a.Id, ReleaseMirror.GITCODE))
        ];
        Release release = new(gitcodeRelease.TagName,
                              gitcodeRelease.Name ?? string.Empty,
                              gitcodeRelease.Prerelease,
                              gitcodeRelease.CreatedAt ?? DateTimeOffset.MinValue,
                              gitcodeRelease.Body ?? string.Empty,
                              $"https://gitcode.com/{this.Repository}/releases/{Uri.EscapeDataString(gitcodeRelease.TagName)}",
                              assets)
        {
            Channel = this.MirroredChannel
        };

        return release;
    }
}
