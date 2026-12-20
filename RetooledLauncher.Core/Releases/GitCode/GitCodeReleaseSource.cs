using System.Net.Http.Headers;
using System.Text.Json;
using KSP.Retooled.Launcher.Common.Exceptions;
using KSP.Retooled.Launcher.Releases.GitHub;
using KSP.Retooled.Launcher.Utils;

namespace KSP.Retooled.Launcher.Releases.GitCode;

/// <summary>
/// Lists the releases of a GitCode (gitcode.com) repository that mirrors a GitHub one. Its API answers anonymously in
/// much the same shape as GitHub's. The releases carry <paramref name="mirroredChannel"/>, the GitHub channel they mirror, so
/// a patch installed from either is the same release to the launcher.
/// </summary>
/// <param name="mirroredChannel">The GitHub release channel this GitCode release source is mirroring</param>
public sealed class GitCodeReleaseSource(HttpClient http, ReleaseChannel mirroredChannel) : IReleaseSource
{
    private const int MAX_PAGES = 10;

    private ReleaseChannel MirroredChannel { get; } = mirroredChannel;

    private ReleaseChannel Channel { get; } = mirroredChannel.Mirror ?? throw new InvalidOperationException("GitCode release source requires a valid mirror channel");

    public string Repository { get; } = mirroredChannel.Mirror.Repository;

    public async Task<IReadOnlyList<Release>> GetReleasesAsync(CancellationToken cancellation = default)
    {
        if (!this.Channel.IsValidRepository)
        {
            throw new LauncherException($"'{this.Channel}' is not a GitCode repository (owner/name)");
        }

        List<Release> releases = [];
        int pages = 1;
        for (int page = 1; page <= pages && page <= MAX_PAGES; page++)
        {
            string url = $"https://api.gitcode.com/api/v5/repos/{this.Repository}/releases?per_page=100&page={page}";
            using HttpRequestMessage request = Request(url, "application/json");
            using HttpResponseMessage response = await http.SendAsync(request, cancellation).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new LauncherException($"GitCode answered {(int)response.StatusCode} {response.ReasonPhrase} for {this.Repository}'s releases");
            }

            await using Stream body = await response
                                           .Content.ReadAsStreamAsync(cancellation)
                                           .ConfigureAwait(false);

            List<GitCodeRelease> items = await JsonSerializer.DeserializeAsync(body, GitCodeJsonContext.Default.ListGitCodeRelease, cancellation)
                                                             .ConfigureAwait(false) ?? [];

            releases.AddRange(items.Select(r => Convert(r) with { Channel = this.MirroredChannel }));
            if (response.Headers.TryGetValues("total_page", out IEnumerable<string>? values)
             && int.TryParse(values.FirstOrDefault(), out int total))
            {
                pages = total;
            }
        }

        return releases;
    }

    public IEnumerable<HttpRequestMessage> AssetRequests(Release release, ReleaseAsset asset)
    {
        yield return Request(asset.DownloadUrl, "application/octet-stream");
    }

    /// <summary>
    /// Where GitCode serves the file <paramref name="name"/> of the release tagged <paramref name="tag"/>.
    /// </summary>
    public string DownloadUrl(string tag, string name) => $"https://gitcode.com/{this.Repository}/releases/download/{Uri.EscapeDataString(tag)}/{Uri.EscapeDataString(name)}";

    /// <summary>
    /// Whether <paramref name="asset"/> was listed by GitCode rather than GitHub.
    /// </summary>
    public static bool IsGitCodeAsset(ReleaseAsset asset) => Uri.TryCreate(asset.DownloadUrl, UriKind.Absolute, out Uri? uri)
                                                          && (uri.Host is "gitcode.com" || uri.Host.EndsWith(".gitcode.com", StringComparison.Ordinal));

    private static HttpRequestMessage Request(string url, string accept)
    {
        HttpRequestMessage request = new(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("KSPRetooledLauncher", LauncherInfo.Version));
        return request;
    }

    private Release Convert(GitCodeRelease r) => new(r.TagName,
                                                     r.Name ?? string.Empty,
                                                     r.Prerelease,
                                                     r.CreatedAt ?? DateTimeOffset.MinValue,
                                                     r.Body ?? string.Empty,
                                                     $"https://gitcode.com/{this.Repository}/releases/{Uri.EscapeDataString(r.TagName)}",
                                                     [
                                                         ..(r.Assets ?? [])
                                                           // the rest are archives of the source that GitCode adds to every release
                                                          .Where(a => a.Type is "attach")
                                                          .Select(a => new ReleaseAsset(a.Name,
                                                                                        a.Size ?? 0,
                                                                                        a.BrowserDownloadUrl,
                                                                                        a.BrowserDownloadUrl,
                                                                                        GitHubReleaseSource.Sha256(a.Digest)))
                                                     ]);
}
