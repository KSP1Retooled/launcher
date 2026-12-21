using KSP.Retooled.Launcher.Common;
using KSP.Retooled.Launcher.Releases;
using KSP.Retooled.Launcher.Releases.GitHub;
using KSP.Retooled.Launcher.Tests.Mocking;
using KSP.Retooled.Launcher.Utils;
using Octokit;
using Octokit.Internal;
using Refit;
using Xunit;
using Release = KSP.Retooled.Launcher.Releases.Release;
using ReleaseAsset = KSP.Retooled.Launcher.Releases.ReleaseAsset;

namespace KSP.Retooled.Launcher.Tests;

public sealed class GitHubReleaseSourceTests
{
    private const string PAGE1 = "https://api.github.com/repos/o/r/releases?per_page=100";
    private const string PAGE2 = "https://api.github.com/repos/o/r/releases?per_page=100&page=2";
    private static readonly ReleaseChannel TestChannel = new("o", "r");
    private static readonly ReleaseChannel TestDebugChannel = TestChannel with { Flags = ChannelFlags.DEBUG };

    private (IGitHubClient, IGitHubDownloadClient) FromHttp(FakeHttp http)
    {
        ProductHeaderValue header = new("KSPRetooledLauncher", LauncherInfo.Version);
        IConnection connection = new Connection(header, new HttpClientAdapter(() => http));
        IGitHubClient githubClient = new GitHubClient(connection);

        IGitHubDownloadClient downloadClient = RestService.ForGenerated<IGitHubDownloadClient>(new HttpClient(http) { BaseAddress = new Uri("https://api.github.com") });

        return (githubClient, downloadClient);
    }

    public static readonly (ReleaseChannel, string)[] AChannelPicksItsOwnPatchFromItsRepositoryData =
    [
        (TestChannel, "retooled-windows.rtpatch"),
        (TestDebugChannel, "retooled-windows-debug.rtpatch")
    ];

    [Theory, MemberData(nameof(AChannelPicksItsOwnPatchFromItsRepositoryData))]
    public async Task AChannelPicksItsOwnPatchFromItsRepository(ReleaseChannel channel, string expected)
    {
        FakeHttp http = new();
        http.Json(PAGE1,
                  """
                  [ { "tag_name": "v1.0.0", "prerelease": false, "draft": false, "published_at": "2026-01-01T00:00:00Z",
                      "assets": [
                        { "name": "retooled-windows.rtpatch", "size": 1, "url": "a", "browser_download_url": "a" },
                        { "name": "retooled-windows-debug.rtpatch", "size": 2, "url": "b", "browser_download_url": "b" }
                      ] } ]
                  """);

        (IGitHubClient githubClient, IGitHubDownloadClient downloadClient) = FromHttp(http);
        Release release = Assert.Single(await new GitHubReleaseSource(githubClient, downloadClient, channel).GetReleasesAsync(TestContext.Current.CancellationToken));

        Assert.Equal(channel, release.Channel);
        Assert.Equal(expected, release.PatchFor(Platform.WINDOWS)?.Name);
    }

    [Fact]
    public void AReleaseWithoutDebugPatchesCannotBeInstalledFromTheDEBUG_CHANNEL()
    {
        ReleaseAsset asset = new(Release.PatchName(Platform.WINDOWS), 1, "a", "a", null);
        Release release = new("v1.0.0", string.Empty, false, default, string.Empty, string.Empty, [asset]);

        Assert.Same(asset, (release with { Channel = TestChannel }).PatchFor(Platform.WINDOWS));
        Assert.Null((release with { Channel = TestDebugChannel }).PatchFor(Platform.WINDOWS));
    }

    public static readonly (ReleaseChannel, bool)[] OnlyTheBuiltInChannelsAreKeptOutOfTheSavedListData =
    [
        (LauncherInfo.DefaultChannel, true),
        (LauncherInfo.DebugChannel, true),
        (LauncherInfo.ExperimentalChannel, true),
        (TestChannel, false),
        (TestDebugChannel, false),
    ];

    [Theory, MemberData(nameof(OnlyTheBuiltInChannelsAreKeptOutOfTheSavedListData))]
    public void OnlyTheBuiltInChannelsAreKeptOutOfTheSavedList(ReleaseChannel channel, bool builtIn) => Assert.Equal(builtIn, channel.IsBuiltin);

    [Fact]
    public async Task ReadsEveryPageAndDropsDrafts()
    {
        FakeHttp http = new();
        http.Json(PAGE1,
                  """
                  [
                    { "tag_name": "v1.1.0-beta.1", "name": "Beta", "prerelease": true, "draft": false, "published_at": "2026-02-01T00:00:00Z",
                      "body": "notes", "html_url": "https://github.com/o/r/releases/v1.1.0-beta.1",
                      "assets": [ { "name": "retooled-windows.rtpatch", "size": 12, "url": "https://api.github.com/assets/1",
                                    "browser_download_url": "https://github.com/dl/1", "digest": "sha256:ABCDEF" } ] },
                    { "tag_name": "v2.0.0", "draft": true, "prerelease": false, "assets": [] }
                  ]
                  """,
                  PAGE2);

        http.Json(PAGE2,
                  """[ { "tag_name": "v1.0.0", "prerelease": false, "draft": false, "published_at": "2026-01-01T00:00:00Z", "assets": [] } ]""");

        (IGitHubClient githubClient, IGitHubDownloadClient downloadClient) = FromHttp(http);
        IReadOnlyList<Release> releases = await new GitHubReleaseSource(githubClient, downloadClient, TestChannel).GetReleasesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["v1.1.0-beta.1", "v1.0.0"], releases.Select(r => r.Tag));
        Assert.All(releases, r => Assert.Equal(TestChannel, r.Channel));
        Release beta = releases[0];
        Assert.True(beta.Prerelease);
        Assert.False(releases[1].Prerelease);
        ReleaseAsset asset = Assert.Single(beta.Assets);
        Assert.Equal("abcdef", asset.Sha256);
        Assert.Same(asset, beta.PatchFor(Platform.WINDOWS));
        Assert.Null(beta.PatchFor(Platform.LINUX));
        Assert.All(http.requests, r => Assert.Contains("KSPRetooledLauncher", r.Headers.UserAgent.ToString()));
    }

    public static readonly (ReleaseChannel, bool)[] ValidatesRepositoryNamesData =
    [
        (new ReleaseChannel("KSP1Retooled", "retooled"), true),
        (new ReleaseChannel("a", "b.c-d_e"), true),
        (new ReleaseChannel("noslash", string.Empty), false),
        (new ReleaseChannel(string.Empty, "noslash"), false),
        (new ReleaseChannel("a/b", "c"), false),
        (new ReleaseChannel("a/..", "c"), false),
    ];

    [Theory, MemberData(nameof(ValidatesRepositoryNamesData))]
    public void ValidatesRepositoryNames(ReleaseChannel channel, bool valid) => Assert.Equal(valid, channel.IsValidRepository);
}
