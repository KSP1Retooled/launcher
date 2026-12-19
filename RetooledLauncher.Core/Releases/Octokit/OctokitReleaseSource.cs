using Octokit;

namespace KSP.Retooled.Launcher.Releases.Octokit;

public sealed class OctokitReleaseSource(IGitHubClient client) : IReleaseSource
{
    private IGitHubClient Client { get; } = client;

    /// <inheritdoc />
    public async Task<IReadOnlyList<Release>> GetReleasesAsync(CancellationToken cancellation = default)
    {
        return await Task.FromResult<IReadOnlyList<Release>>([]);
    }

    /// <inheritdoc />
    public IEnumerable<HttpRequestMessage> AssetRequests(Release release, ReleaseAsset asset)
    {
        yield break;
    }
}
