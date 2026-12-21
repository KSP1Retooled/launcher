using System.Security.Cryptography;
using KSP.Retooled.Launcher.Common;
using KSP.Retooled.Launcher.Common.Exceptions;
using KSP.Retooled.Launcher.Patches;
using KSP.Retooled.Launcher.Releases;
using KSP.Retooled.Launcher.Releases.Octokit;
using KSP.Retooled.Launcher.Tests.Mocking;
using KSP.Retooled.Launcher.Utils;
using Octokit;
using Octokit.Internal;
using Refit;
using Xunit;
using Release = KSP.Retooled.Launcher.Releases.Release;
using ReleaseAsset = KSP.Retooled.Launcher.Releases.ReleaseAsset;

namespace KSP.Retooled.Launcher.Tests;

public sealed class PatchCacheTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "retooled-launcher-" + Guid.NewGuid().ToString("N"));

    private static readonly ReleaseChannel TestChannel = new("o", "r");

    public void Dispose()
    {
        if (Directory.Exists(this.root))
        {
            Directory.Delete(this.root, true);
        }
    }

    private static Release WithPatch(string tag, byte[] bytes, bool digest) => new(tag,
                                                                                   string.Empty,
                                                                                   false,
                                                                                   DateTimeOffset.UnixEpoch,
                                                                                   string.Empty,
                                                                                   string.Empty,
                                                                                   [
                                                                                       new ReleaseAsset("retooled-linux.rtpatch",
                                                                                                        bytes.Length,
                                                                                                        $"https://dl/{tag}",
                                                                                                        $"https://api/{tag}",
                                                                                                        digest ? Convert.ToHexStringLower(SHA256.HashData(bytes)) : null,
                                                                                                        tag.GetHashCode())
                                                                                   ]);

    private (IGitHubClient, IOctokitDownloadClient) FromHttp(FakeHttp http)
    {
        ProductHeaderValue header = new("KSPRetooledLauncher", LauncherInfo.Version);
        IConnection connection = new Connection(header, new HttpClientAdapter(() => http));
        IGitHubClient gitHubClient = new GitHubClient(connection);

        IOctokitDownloadClient downloadClient = RestService.ForGenerated<IOctokitDownloadClient>(new HttpClient(http) { BaseAddress = new Uri("https://api.github.com") });

        return (gitHubClient, downloadClient);
    }

    [Fact]
    public async Task DownloadsOnceThenReusesTheVerifiedFile()
    {
        byte[] bytes = [.."patch bytes"u8];
        FakeHttp http = new();
        http.Bytes($"https://api.github.com/repos/{TestChannel.Owner}/{TestChannel.Name}/releases/assets/{"v1".GetHashCode()}", bytes);
        HttpClient client = new(http);
        (IGitHubClient gitHubClient, IOctokitDownloadClient downloadClient) = FromHttp(http);
        PatchCache cache = new(client, new OctokitReleaseSource(gitHubClient, downloadClient, TestChannel), this.root);
        Release release = WithPatch("v1", bytes, true);

        string path = await cache.GetPatchAsync(release, Platform.LINUX, null, CancellationToken.None);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        await cache.GetPatchAsync(release, Platform.LINUX, null, CancellationToken.None);
        Assert.Single(http.requests);
    }

    [Fact]
    public async Task ANewBuildOfAReleaseDoesNotOverwriteTheOldOne()
    {
        byte[] first = [.."first build"u8];
        byte[] second = [.."second build"u8];
        FakeHttp http = new();
        HttpClient client = new(http);
        (IGitHubClient gitHubClient, IOctokitDownloadClient downloadClient) = FromHttp(http);
        PatchCache cache = new(client, new OctokitReleaseSource(gitHubClient, downloadClient, TestChannel), this.root);

        http.Bytes($"https://api.github.com/repos/{TestChannel.Owner}/{TestChannel.Name}/releases/assets/{"pr-1".GetHashCode()}", first);
        string old = await cache.GetPatchAsync(WithPatch("pr-1", first, true), Platform.LINUX, null, CancellationToken.None);
        http.Bytes($"https://api.github.com/repos/{TestChannel.Owner}/{TestChannel.Name}/releases/assets/{"pr-1".GetHashCode()}", second);
        string rebuilt = await cache.GetPatchAsync(WithPatch("pr-1", second, true), Platform.LINUX, null, CancellationToken.None);

        Assert.NotEqual(old, rebuilt);
        Assert.Equal(first, await File.ReadAllBytesAsync(old, TestContext.Current.CancellationToken));
        Assert.Equal(second, await File.ReadAllBytesAsync(rebuilt, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DownloadsFromTheMirrorWhenGitHubFails()
    {
        byte[] bytes = [1, 2, 3];
        FakeHttp http = new();
        http.routes[$"https://api.github.com/repositories/{LauncherInfo.DefaultChannel.ID}/releases/assets/{"v1".GetHashCode()}"] =
            () => throw new HttpRequestException("connection reset");

        http.Bytes("https://gitcode.com/ksp1retooled/retooled/releases/download/v1/retooled-linux.rtpatch",
                   bytes);

        HttpClient client = new(http);
        (IGitHubClient gitHubClient, IOctokitDownloadClient downloadClient) = FromHttp(http);

        PatchCache cache = new(client,
                               MirroredReleaseSource.For(client, gitHubClient, downloadClient, LauncherInfo.DefaultChannel, "secret"), this.root);

        Release release = new("v1",
                              string.Empty,
                              false,
                              DateTimeOffset.UnixEpoch,
                              string.Empty,
                              string.Empty,
                              [
                                  new ReleaseAsset("retooled-linux.rtpatch",
                                                   bytes.Length,
                                                   $"https://api.github.com/repositories/{LauncherInfo.DefaultChannel.ID}/releases/assets/{"v1".GetHashCode()}",
                                                   "https://github.com/KSP1Retooled/retooled/releases/download/v1/retooled-linux.rtpatch",
                                                   Convert.ToHexStringLower(SHA256.HashData(bytes)))
                              ]) { Channel = LauncherInfo.DefaultChannel };

        string path = await cache.GetPatchAsync(release, Platform.LINUX, null, CancellationToken.None);

        Assert.Equal(bytes, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.Equal(2, http.requests.Count);
        // the GitHub token stays with GitHub
        Assert.Null(http.requests[1].Headers.Authorization);
    }

    [Fact]
    public async Task RejectsADownloadThatDoesNotMatchTheDigest()
    {
        FakeHttp http = new();
        http.Bytes($"https://api.github.com/repos/{TestChannel.Owner}/{TestChannel.Name}/releases/assets/{"v1".GetHashCode()}", [.."tampered!!!"u8]);
        HttpClient client = new(http);
        (IGitHubClient gitHubClient, IOctokitDownloadClient downloadClient) = FromHttp(http);
        PatchCache cache = new(client, new OctokitReleaseSource(gitHubClient, downloadClient, TestChannel), this.root);

        await Assert.ThrowsAsync<LauncherException>(() =>
                                                        cache.GetPatchAsync(WithPatch("v1", [.."patch bytes"u8], true),
                                                                            Platform.LINUX,
                                                                            null,
                                                                            CancellationToken.None));

        Assert.Empty(Directory.EnumerateFiles(this.root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task PruneKeepsOnlyTheNamedReleases()
    {
        FakeHttp http = new();
        http.Bytes($"https://api.github.com/repos/{TestChannel.Owner}/{TestChannel.Name}/releases/assets/{"v1".GetHashCode()}", [1]);
        http.Bytes($"https://api.github.com/repos/{TestChannel.Owner}/{TestChannel.Name}/releases/assets/{"release/v2".GetHashCode()}", [2]);
        HttpClient client = new(http);
        (IGitHubClient gitHubClient, IOctokitDownloadClient downloadClient) = FromHttp(http);
        PatchCache cache = new(client, new OctokitReleaseSource(gitHubClient, downloadClient, TestChannel), this.root);
        string old = await cache.GetPatchAsync(WithPatch("v1", [1], false), Platform.LINUX, null, CancellationToken.None);
        string kept = await cache.GetPatchAsync(WithPatch("release/v2", [2], false),
                                                Platform.LINUX,
                                                null,
                                                CancellationToken.None);

        cache.Prune([kept]);
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(kept));
    }

    [Fact]
    public async Task TheSameTagInTwoChannelsDoesNotShareACacheEntry()
    {
        FakeHttp http = new();
        http.Bytes($"https://api.github.com/repos/{TestChannel.Owner}/{TestChannel.Name}/releases/assets/{"v1".GetHashCode()}", [1, 2, 3]);
        HttpClient client = new(http);
        (IGitHubClient gitHubClient, IOctokitDownloadClient downloadClient) = FromHttp(http);
        PatchCache cache = new(client, new OctokitReleaseSource(gitHubClient, downloadClient, TestChannel), this.root);
        Release release = WithPatch("v1", [1, 2, 3], false);

        string first = await cache.GetPatchAsync(release with { Channel = new ReleaseChannel("a", "one") },
                                                 Platform.LINUX,
                                                 null,
                                                 CancellationToken.None);

        string second = await cache.GetPatchAsync(release with { Channel = new ReleaseChannel("a", "two") },
                                                  Platform.LINUX,
                                                  null,
                                                  CancellationToken.None);

        Assert.NotEqual(first, second);
        Assert.Equal(2, http.requests.Count);
    }

    [Fact]
    public async Task ImportKeepsACopyPerContent()
    {
        Directory.CreateDirectory(this.root);
        string file = Path.Combine(this.root, "mine.rtpatch");
        FakeHttp http = new();
        HttpClient client = new(new FakeHttp());
        (IGitHubClient gitHubClient, IOctokitDownloadClient downloadClient) = FromHttp(http);
        PatchCache cache = new(client,
                               new OctokitReleaseSource(gitHubClient, downloadClient, TestChannel),
                               Path.Combine(this.root, "cache"));

        File.WriteAllBytes(file, [1, 2, 3]);
        string first = await cache.ImportAsync(file, null, CancellationToken.None);
        Assert.Equal(first, await cache.ImportAsync(file, null, CancellationToken.None));

        // a rebuild under the same name must leave the copy of the installed patch alone
        File.WriteAllBytes(file, [4, 5, 6]);
        string second = await cache.ImportAsync(file, null, CancellationToken.None);
        File.Delete(file);

        Assert.NotEqual(first, second);
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(first, TestContext.Current.CancellationToken));
        Assert.Equal([4, 5, 6], await File.ReadAllBytesAsync(second, TestContext.Current.CancellationToken));

        cache.Prune([second]);
        Assert.False(File.Exists(first));
        Assert.True(File.Exists(second));
    }
}
