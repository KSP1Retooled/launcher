using System.Net;
using KSP.Retooled.Launcher.Releases.GitHub;
using Octokit;
using Octokit.Caching;
using Octokit.Internal;
using Xunit;

namespace KSP.Retooled.Launcher.Tests;

public sealed class GitHubResponseCacheTests : IDisposable
{
    private const string DEFAULT_BODY = """{"message":"test"}""";

    private readonly DirectoryInfo root;
    private readonly FileInfo cacheFile;
    private readonly GitHubResponseCache cache;

    private static IRequest CreateTestRequest(HttpMethod? method = null,
                                              string baseAddress = "https://api.github.com",
                                              string endpoint = "/repos/owner/repo/releases",
                                              Dictionary<string, string>? parameters = null,
                                              Dictionary<string, string>? headers = null)
    {
        Request request = new()
        {
            Method      = method ?? HttpMethod.Get,
            BaseAddress = new Uri(baseAddress),
            Endpoint    = new Uri(endpoint, UriKind.Relative),
        };

        if (parameters is not null)
        {
            foreach ((string key, string value) in parameters)
            {
                request.Parameters[key] = value;
            }
        }

        if (headers is not null)
        {
            foreach ((string key, string value) in headers)
            {
                request.Headers[key] = value;
            }
        }

        return request;
    }

    private static CachedResponse.V1 CreateTestResponse(object? body, int statusCode = 200, string contentType = "application/json", string? etag = null)
    {
        Dictionary<string, string> headers = new()
        {
            ["X-Cache"] = "HIT",
            ["X-Test-Header"] = "test-value",
        };
        Dictionary<string, Uri> links = new()
        {
            ["API"] = new Uri("https://api.github.com")
        };
        string[] oauthScopes = ["repo", "gist"];
        string[] acceptedOauthScopes = ["public_repo"];
        RateLimit rateLimit = new(60, 60, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds());
        ApiInfo apiInfo = new(links, oauthScopes, acceptedOauthScopes, etag, rateLimit, TimeSpan.FromMinutes(5));

        return new CachedResponse.V1(body, headers, apiInfo, (HttpStatusCode)statusCode, contentType);
    }

    public GitHubResponseCacheTests()
    {
        this.root = new DirectoryInfo(Path.Combine(Path.GetTempPath(), $"retooled-cache-{Guid.NewGuid():N}"));
        this.root.Create();
        this.cacheFile = new FileInfo(Path.Combine(this.root.FullName, "cache.json"));
        this.cache = new GitHubResponseCache(this.cacheFile);
    }

    public void Dispose()
    {
        if (this.root.Exists)
        {
            this.root.Delete(true);
        }
    }

    [Theory]
    [InlineData(DEFAULT_BODY)]
    [InlineData(null)]
    public async Task SetAndGetRoundTrip(object? body)
    {
        IRequest request = CreateTestRequest();
        CachedResponse.V1 response = CreateTestResponse(body);
        await this.cache.SetAsync(request, response);
        CachedResponse.V1? retrieved = await this.cache.GetAsync(request);

        Assert.NotNull(retrieved);
        Assert.Equal(response.Body, retrieved.Body);
        Assert.Equal<KeyValuePair<string, string>>(response.Headers, retrieved.Headers);
        Assert.Equal<KeyValuePair<string, Uri>>(response.ApiInfo.Links, retrieved.ApiInfo.Links);
        Assert.Equal<string>(response.ApiInfo.OauthScopes, retrieved.ApiInfo.OauthScopes);
        Assert.Equal<string>(response.ApiInfo.AcceptedOauthScopes, retrieved.ApiInfo.AcceptedOauthScopes);
        Assert.Equal(response.ApiInfo.Etag, retrieved.ApiInfo.Etag);
        Assert.Null(retrieved.ApiInfo.RateLimit);
        Assert.Equal(response.ApiInfo.ServerTimeDifference, retrieved.ApiInfo.ServerTimeDifference);
        Assert.Equal(response.StatusCode, retrieved.StatusCode);
        Assert.Equal(response.ContentType, retrieved.ContentType);
    }

    [Fact]
    public async Task GetReturnsNullOnCacheMiss()
    {
        IRequest request = CreateTestRequest();
        CachedResponse.V1? retrieved = await this.cache.GetAsync(request);
        Assert.Null(retrieved);
    }

    public static readonly (object?, bool)[] OnlyNullOrStringBodyGetsSavedData =
    [
        ("""{"message":"test"}""", true),
        ("foobar", true),
        (string.Empty, true),
        (null, true),
        (42, false),
        (new object(), false),
        ("bytearray"u8.ToArray(), false),
        (new StringContent(string.Empty), false)
    ];

    [Theory]
    [MemberData(nameof(OnlyNullOrStringBodyGetsSavedData))]
    public async Task OnlyNullOrStringBodyGetsSaved(object? body, bool shouldCache)
    {
        IRequest request = CreateTestRequest();
        CachedResponse.V1 response = CreateTestResponse(body);
        await this.cache.SetAsync(request, response);
        CachedResponse.V1? retrieved = await this.cache.GetAsync(request);
        Assert.Equal(shouldCache, retrieved is not null);
    }

    public static readonly (HttpMethod, bool)[] GetReturnsNullForNonGetRequestsData =
    [
        (HttpMethod.Get, true),
        (HttpMethod.Put, false),
        (HttpMethod.Post, false),
        (HttpMethod.Delete, false),
        (HttpMethod.Head, false),
        (HttpMethod.Options, false),
        (HttpMethod.Trace, false),
        (HttpMethod.Patch, false)
    ];

    [Theory]
    [MemberData(nameof(GetReturnsNullForNonGetRequestsData))]
    public async Task GetReturnsNullForNonGetRequests(HttpMethod method, bool shouldCache)
    {
        IRequest request = CreateTestRequest(method: method);
        CachedResponse.V1 response = CreateTestResponse(DEFAULT_BODY);
        await this.cache.SetAsync(request, response);
        CachedResponse.V1? retrieved = await this.cache.GetAsync(request);
        Assert.Equal(shouldCache, retrieved is not null);
    }

    [Fact]
    public async Task CachePersistsToDisk()
    {
        IRequest request = CreateTestRequest();

        CachedResponse.V1 response = CreateTestResponse(DEFAULT_BODY);
        await this.cache.SetAsync(request, response);

        // Create a new cache instance (simulating app restart)
        GitHubResponseCache secondCache = new(this.cacheFile);
        CachedResponse.V1? retrieved = await secondCache.GetAsync(request);

        Assert.NotNull(retrieved);
        Assert.Equal(response.Body, retrieved.Body);
        Assert.Equal<KeyValuePair<string, string>>(response.Headers, retrieved.Headers);
        Assert.Equal<KeyValuePair<string, Uri>>(response.ApiInfo.Links, retrieved.ApiInfo.Links);
        Assert.Equal<string>(response.ApiInfo.OauthScopes, retrieved.ApiInfo.OauthScopes);
        Assert.Equal<string>(response.ApiInfo.AcceptedOauthScopes, retrieved.ApiInfo.AcceptedOauthScopes);
        Assert.Equal(response.ApiInfo.Etag, retrieved.ApiInfo.Etag);
        Assert.Null(retrieved.ApiInfo.RateLimit);
        Assert.Equal(response.ApiInfo.ServerTimeDifference, retrieved.ApiInfo.ServerTimeDifference);
        Assert.Equal(response.StatusCode, retrieved.StatusCode);
        Assert.Equal(response.ContentType, retrieved.ContentType);
    }

    public static readonly (IRequest, bool)[] CacheKeyDiffersByRequestData =
    [
        (CreateTestRequest(), true),
        (CreateTestRequest(method: HttpMethod.Post), false),
        (CreateTestRequest(baseAddress: "https://api.other.com"), false),
        (CreateTestRequest(endpoint: "/repos/owner/other/releases"), false),
        (CreateTestRequest(parameters: new Dictionary<string, string> { ["perPage"] = "100" }), false),
        (CreateTestRequest(headers: new Dictionary<string, string> { ["Accept"] = "application/json" }), false),
        (CreateTestRequest(headers: new Dictionary<string, string> { ["If-None-Match"] = "abc123" }), true)
    ];

    [Theory]
    [MemberData(nameof(CacheKeyDiffersByRequestData))]
    public void CacheKeyDiffersByRequest(IRequest request, bool shouldBeSame)
    {
        IRequest defaultRequest = CreateTestRequest();
        string defaultKey = GitHubResponseCache.GetCacheKey(defaultRequest);
        string requestKey = GitHubResponseCache.GetCacheKey(request);
        Assert.Equal(shouldBeSame, defaultKey == requestKey);
    }

    [Fact]
    public async Task ConcurrentSetGetIsThreadSafe()
    {
        const int WORKERS = 1000;
        await Parallel.ForAsync(0, WORKERS, TestContext.Current.CancellationToken, async (i, token) =>
        {
            token.ThrowIfCancellationRequested();
            IRequest request = CreateTestRequest(endpoint: $"/repos/owner/repo/{i}");
            CachedResponse.V1 response = CreateTestResponse($$"""{"index":{{i}}}""");
            await this.cache.SetAsync(request, response);

            token.ThrowIfCancellationRequested();
            CachedResponse.V1? retrieved = await this.cache.GetAsync(request);
            Assert.NotNull(retrieved);
            Assert.Equal(response.Body, retrieved.Body);
        });
    }

    [Fact]
    public async Task CorruptCacheFileIsIgnored()
    {
        // Start by putting something in the cache
        IRequest request = CreateTestRequest();
        CachedResponse.V1 response = CreateTestResponse(DEFAULT_BODY);
        await this.cache.SetAsync(request, response);

        CachedResponse.V1? retrieved = await this.cache.GetAsync(request);
        Assert.NotNull(retrieved);

        await File.WriteAllTextAsync(this.cacheFile.FullName, "foobar", TestContext.Current.CancellationToken);

        // Create a new cache over the corrupted file
        GitHubResponseCache tempCache = new(this.cacheFile);

        // Make sure now we load nothing
        retrieved = await tempCache.GetAsync(request);
        Assert.Null(retrieved);

        // Should still be able to set
        await tempCache.SetAsync(request, response);
        retrieved = await tempCache.GetAsync(request);
        Assert.NotNull(retrieved);
    }

    [Fact]
    public void CreateDirectoryIfMissing()
    {
        string nestedPath = Path.Combine(this.root.FullName, "nested", "directory", "cache.json");
        FileInfo nestedFile = new(nestedPath);

        Assert.False(nestedFile.Directory?.Exists);

        // ReSharper disable once UnusedVariable
        GitHubResponseCache nestedCache = new(nestedFile);
        Assert.True(nestedFile.Directory?.Exists);
    }

    [Theory]
    [InlineData("cache.json", "cache.json")]
    [InlineData("cache.json", "other.json")]
    [InlineData("cache.json", "test.txt")]
    [InlineData("cache.json", "abc")]
    public void FilesGetTheRightSemaphore(string first, string second)
    {
        FileInfo firstFile  = new(first);
        FileInfo secondFile = new(second);

        SemaphoreSlim firstSemaphore  = GitHubResponseCache.GetFileLock(firstFile);
        SemaphoreSlim secondSemaphore = GitHubResponseCache.GetFileLock(secondFile);

        Assert.Equal(ReferenceEquals(firstSemaphore,secondSemaphore), first == second);
    }

    [Fact]
    public async Task TempFileIsCleanedUp()
    {
        IRequest request = CreateTestRequest();
        CachedResponse.V1 response = CreateTestResponse(DEFAULT_BODY);
        await this.cache.SetAsync(request, response);

        // Check for temp files matching the pattern
        FileInfo[] tempFiles = this.root.GetFiles("*cache.json*.tmp");
        Assert.Empty(tempFiles);
    }
}
