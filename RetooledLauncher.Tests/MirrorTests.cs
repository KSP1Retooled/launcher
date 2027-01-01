using System.Net;
using System.Text;
using KSP.Retooled.Launcher.Common.Exceptions;
using KSP.Retooled.Launcher.Releases;
using KSP.Retooled.Launcher.Releases.GitCode;
using KSP.Retooled.Launcher.Releases.GitCode.Models;
using KSP.Retooled.Launcher.Releases.GitHub;
using KSP.Retooled.Launcher.Settings;
using KSP.Retooled.Launcher.Tests.Mocking;
using KSP.Retooled.Launcher.Utils;
using Microsoft.Extensions.Logging.Testing;
using Octokit;
using Octokit.Internal;
using Refit;
using Xunit;
using Release = KSP.Retooled.Launcher.Releases.Release;
using ReleaseAsset = KSP.Retooled.Launcher.Releases.ReleaseAsset;

namespace KSP.Retooled.Launcher.Tests;

public sealed class MirrorTests
{
    private static readonly string GitHubList = $"https://api.github.com/repos/{LauncherInfo.DefaultChannel.Repository}/releases?per_page=100";
    private static readonly string GitCodeList = $"https://api.gitcode.com/api/v5/repos/{LauncherInfo.DefaultChannel.Mirror!.Repository}/releases?page=1&per_page=100";

    private const string GITCODE_JSON =
    """
    [
      {
        "tag_name": "1.13.0-rc6",
        "name": "RC 6",
        "prerelease": true,
        "body": "notes",
        "created_at": "2026-11-11T19:02:45+08:00", "release_status": "pre",
        "assets": [
          {
            "browser_download_url": "https://raw.gitcode.com/ksp1retooled/retooled/archive/refs/heads/1.13.0-rc6.zip",
            "name": "1.13.0-rc6.zip",
            "type": "source"
          },
          {
            "browser_download_url": "https://gitcode.com/ksp1retooled/retooled/releases/download/1.13.0-rc6/retooled-windows.rtpatch",
            "name": "retooled-windows.rtpatch",
            "type": "attach",
            "id": 1,
            "size": 3,
            "digest": "sha256:ABC"
          }
        ]
      }
    ]
    """;

    private static readonly ReleaseChannel TestChannel = new("o", "r");

    private readonly FakeLogger<MirroredReleaseSource> logger = new(FakeLogCollector.Create(new FakeLogCollectorOptions
    {
        OutputSink = Console.WriteLine
    }));

    private static (IGitHubClient, IGitHubDownloadClient, IGitCodeClient) FromHttp(FakeHttp http)
    {
        ProductHeaderValue header = new(LauncherInfo.USER_AGENT, LauncherInfo.Version);
        IConnection connection = new Connection(header, new HttpClientAdapter(() => http));
        IGitHubClient githubClient = new GitHubClient(connection);
        IGitHubDownloadClient downloadClient = RestService.ForGenerated<IGitHubDownloadClient>(new HttpClient(http) { BaseAddress = new Uri("https://api.github.com") });

        HttpClient gitcodeHttpClient = new(http) { BaseAddress = new Uri("https://api.gitcode.com/api/v5") };
        RefitSettings gitcodeRefitSettings = new() { ContentSerializer = new SystemTextJsonContentSerializer(GitCodeJsonContext.Default.Options) };
        IGitCodeClient gitcodeClient = RestService.ForGenerated<IGitCodeClient>(gitcodeHttpClient, gitcodeRefitSettings);

        return (githubClient, downloadClient, gitcodeClient);
    }

    public static readonly (ReleaseChannel, ReleaseChannel?)[] OnlyTheDefaultChannelHasAMirrorData =
    [
        (LauncherInfo.DefaultChannel, LauncherInfo.DefaultChannelMirror),
        (LauncherInfo.DebugChannel, LauncherInfo.DebugChannelMirror),
        (TestChannel, null)
    ];

    [Theory, MemberData(nameof(OnlyTheDefaultChannelHasAMirrorData))]
    public void OnlyTheDefaultChannelHasAMirror(ReleaseChannel channel, ReleaseChannel? mirror) => Assert.Equal(mirror, channel.Mirror);

    [Fact]
    public void AChannelWithoutAMirrorIsListedFromGitHubAlone()
    {
        FakeHttp http = new();
        (IGitHubClient githubClient, IGitHubDownloadClient downloadClient, IGitCodeClient gitcodeClient) = FromHttp(http);
        Assert.IsType<GitHubReleaseSource>(MirroredReleaseSource.For(githubClient, downloadClient, gitcodeClient, TestChannel));
        Assert.IsType<MirroredReleaseSource>(MirroredReleaseSource.For(githubClient, downloadClient, gitcodeClient, LauncherInfo.DebugChannel));
    }

    [Fact]
    public async Task ReadsGitCodeReleasesAsTheChannelTheyMirror()
    {
        FakeHttp http = new();
        http.Json(GitCodeList, GITCODE_JSON);

        (_, _, IGitCodeClient gitcodeClient) = FromHttp(http);
        Release release = Assert.Single(await new GitCodeReleaseSource(gitcodeClient, LauncherInfo.DebugChannel).GetReleasesAsync(TestContext.Current.CancellationToken));

        Assert.Equal(LauncherInfo.DebugChannel.ToString(), release.Channel?.ToString());
        Assert.True(release.Prerelease);
        Assert.Equal("https://gitcode.com/ksp1retooled/retooled/releases/1.13.0-rc6", release.PageUrl);
        ReleaseAsset asset = Assert.Single(release.Assets);
        Assert.Equal("retooled-windows.rtpatch", asset.Name);
        Assert.Equal(3, asset.Size);
        Assert.Equal("abc", asset.Sha256);
    }

    [Fact]
    public async Task ListsFromGitHubWhenItAnswers()
    {
        FakeHttp http = new();
        http.Json(GitHubList, """[ { "tag_name": "v1", "assets": [] } ]""");
        http.Json(GitCodeList, GITCODE_JSON);
        (IGitHubClient githubClient, IGitHubDownloadClient downloadClient, IGitCodeClient gitcodeClient) = FromHttp(http);

        IReadOnlyList<Release> releases = await MirroredReleaseSource
                                               .For(githubClient, downloadClient, gitcodeClient, LauncherInfo.DefaultChannel)
                                               .GetReleasesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["v1"], releases.Select(r => r.Tag));
        Assert.DoesNotContain(http.requests, r => r.RequestUri!.Host.EndsWith("gitcode.com"));
    }

    [Fact]
    public async Task ListsFromTheMirrorWhenGitHubFails()
    {
        FakeHttp http = new();
        http.routes[GitHubList] = () => throw new HttpRequestException("no route to host");
        http.Json(GitCodeList, GITCODE_JSON);
        (IGitHubClient githubClient, IGitHubDownloadClient downloadClient, IGitCodeClient gitcodeClient) = FromHttp(http);

        IReadOnlyList<Release> releases = await MirroredReleaseSource
                                               .For(githubClient, downloadClient, gitcodeClient, LauncherInfo.DefaultChannel, logger: this.logger)
                                               .GetReleasesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["1.13.0-rc6"], releases.Select(r => r.Tag));
        Assert.All(releases, r => Assert.Equal(LauncherInfo.DefaultChannel, r.Channel));

        IReadOnlyList<FakeLogRecord> records = this.logger.Collector.GetSnapshot();
        Assert.Contains(records, record => record.Message.Contains("no route to host", StringComparison.OrdinalIgnoreCase));
    }

    public static readonly (HttpStatusCode, string, string)[] ListsFromTheMirrorWhenGitHubAnswersWithAnErrorData =
    [
        (HttpStatusCode.Forbidden, "API rate limit exceeded for 192.0.2.1.", "2027-01-01 00:00:00Z"),
        (HttpStatusCode.Forbidden, "You have exceeded a secondary rate limit.", "403"),
        (HttpStatusCode.Forbidden, "Forbidden", "403"),
        (HttpStatusCode.TooManyRequests, "Too many requests", "429"),
        (HttpStatusCode.NotFound, "Not Found", "404"),
        (HttpStatusCode.ServiceUnavailable, "Unavailable", "503")
    ];

    [Theory, MemberData(nameof(ListsFromTheMirrorWhenGitHubAnswersWithAnErrorData))]
    public async Task ListsFromTheMirrorWhenGitHubAnswersWithAnError(HttpStatusCode status, string message, string logged)
    {
        FakeHttp http = new();
        http.routes[GitHubList] = () => new HttpResponseMessage(status)
        {
            Content = new StringContent($$"""{ "message": "{{message}}" }""", Encoding.UTF8, "application/json"),
            Headers =
            {
                { "X-RateLimit-Limit", "60" },
                { "X-RateLimit-Remaining", "0" },
                { "X-RateLimit-Reset", "1798761600" } // 2027-01-01T00:00:00Z
            }
        };
        http.Json(GitCodeList, GITCODE_JSON);
        (IGitHubClient githubClient, IGitHubDownloadClient downloadClient, IGitCodeClient gitcodeClient) = FromHttp(http);

        IReadOnlyList<Release> releases = await MirroredReleaseSource.For(githubClient, downloadClient, gitcodeClient, LauncherInfo.DefaultChannel, logger: this.logger)
                                                                     .GetReleasesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["1.13.0-rc6"], releases.Select(r => r.Tag));
        Assert.Contains(this.logger.Collector.GetSnapshot(), record => record.Message.Contains(logged, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ReportsBothFailures()
    {
        FakeHttp http = new();
        http.routes[GitHubList] = () => throw new HttpRequestException("no route to host");
        (IGitHubClient githubClient, IGitHubDownloadClient downloadClient, IGitCodeClient gitcodeClient) = FromHttp(http);

        LauncherException error = await Assert.ThrowsAsync<LauncherException>(() =>
                                                                                  MirroredReleaseSource
                                                                                     .For(githubClient, downloadClient, gitcodeClient, LauncherInfo.DefaultChannel)
                                                                                     .GetReleasesAsync(TestContext.Current.CancellationToken));

        Assert.Contains("no route to host", error.Message);
        Assert.Contains("gitcode.com/ksp1retooled/retooled", error.Message);
    }

    [Fact]
    public async Task PreferringGitCodeListsFromItFirst()
    {
        FakeHttp http = new();
        http.Json(GitHubList, """[ { "tag_name": "v1", "assets": [] } ]""");
        http.Json(GitCodeList, GITCODE_JSON);
        (IGitHubClient githubClient, IGitHubDownloadClient downloadClient, IGitCodeClient gitcodeClient) = FromHttp(http);

        IReadOnlyList<Release> releases = await MirroredReleaseSource
                                               .For(githubClient, downloadClient, gitcodeClient, LauncherInfo.DefaultChannel, preferred: ReleaseMirror.GITCODE)
                                               .GetReleasesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["1.13.0-rc6"], releases.Select(r => r.Tag));
        Assert.Single(http.requests);
    }

    [Fact]
    public async Task PreferringGitCodeFallsBackToGitHub()
    {
        FakeHttp http = new();
        http.Json(GitHubList, """[ { "tag_name": "v1", "assets": [] } ]""");
        (IGitHubClient githubClient, IGitHubDownloadClient downloadClient, IGitCodeClient gitcodeClient) = FromHttp(http);

        IReadOnlyList<Release> releases = await MirroredReleaseSource
                                               .For(githubClient, downloadClient, gitcodeClient, LauncherInfo.DefaultChannel, preferred: ReleaseMirror.GITCODE)
                                               .GetReleasesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["v1"], releases.Select(r => r.Tag));
    }

    [Fact]
    public void AGitCodeAssetFallsBackToGitHubsCopy()
    {
        FakeHttp http = new();
        (IGitHubClient githubClient, IGitHubDownloadClient downloadClient, IGitCodeClient gitcodeClient) = FromHttp(http);
        IReleaseSource source = MirroredReleaseSource.For(githubClient, downloadClient, gitcodeClient,
                                                          LauncherInfo.DefaultChannel,
                                                          preferred: ReleaseMirror.GITCODE);

        ReleaseAsset asset = new("retooled-linux.rtpatch", 1, null, 123L);
        Release release = new("v1", string.Empty, false, default, string.Empty, string.Empty, [asset]);

        Assert.Equal([$"https://api.gitcode.com/api/v5/repos/{LauncherInfo.DefaultChannel.Mirror!.Owner}/{LauncherInfo.DefaultChannel.Mirror!.Name}/releases/{release.Tag}/attach_files/{asset.Name}/download",
                      $"https://api.github.com/repos/{LauncherInfo.DefaultChannel.Repository}/releases/assets/{asset.ID}"],
                     source.AssetRequests(release, asset).Select(r => r.RequestUri!.ToString()));
    }

    [Fact]
    public async Task CancellingDoesNotTurnToTheMirror()
    {
        using CancellationTokenSource cancel = new();
        FakeHttp http = new();
        http.routes[GitHubList] = () =>
        {
            // ReSharper disable once AccessToDisposedClosure
            cancel.Cancel();
            throw new TaskCanceledException();
        };

        http.Json(GitCodeList, GITCODE_JSON);
        (IGitHubClient githubClient, IGitHubDownloadClient downloadClient, IGitCodeClient gitcodeClient) = FromHttp(http);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => MirroredReleaseSource.For(githubClient, downloadClient, gitcodeClient, LauncherInfo.DefaultChannel)
                                                                                           .GetReleasesAsync(cancel.Token));
        Assert.Single(http.requests);
    }
}
