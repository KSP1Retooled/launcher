using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Octokit;
using Octokit.Caching;
using Octokit.Internal;

namespace KSP.Retooled.Launcher.Releases.GitHub;

/// <summary>
/// Octokit HTTP request response cache
/// </summary>
internal sealed partial class GitHubResponseCache : IResponseCache
{
    /// <summary>
    /// Cache entry serialization context
    /// </summary>
    [JsonSerializable(typeof(Dictionary<string, Entry>))]
    [JsonSourceGenerationOptions(WriteIndented = true)]
    private sealed partial class GitHubResponseCacheContext : JsonSerializerContext;

    /// <summary>
    /// Serialized cache entry
    /// </summary>
    private sealed class Entry
    {
        public string? Body { get; init; }

        public required Dictionary<string, string> Headers { get; init; }

        public HttpStatusCode StatusCode { get; init; }

        public required string ContentType { get; init; }

        public string? ETag { get; init; }

        public required Dictionary<string, string> Links { get; init; }

        public required string[] OAuthScopes { get; init; }

        public required string[] AcceptedOAuthScopes { get; init; }

        public long ServerTimeDifferenceTicks { get; init; }
    }

    private static readonly ConcurrentDictionary<string, SemaphoreSlim> FileLocks = new();

    private readonly FileInfo file;
    private readonly Dictionary<string, Entry> cache;

    /// <summary>
    /// Creates a new response cache over the given file
    /// </summary>
    /// <param name="file">File to save the cache to</param>
    public GitHubResponseCache(FileInfo file)
    {
        this.file = file;

        if (this.file.Directory?.Exists is false)
        {
            this.file.Directory.Create();
        }

        if (!TryLoadCache(this.file, out this.cache!))
        {
            this.cache = new Dictionary<string, Entry>(10);
        }
    }

    /// <summary>
    /// Gets the cached response for a given request
    /// </summary>
    /// <param name="request">Request to get the response for</param>
    /// <returns>The cached response, or <see langword="null"/> if it wasn't in the cache</returns>
    public async Task<CachedResponse.V1?> GetAsync(IRequest request)
    {
        if (request.Method != HttpMethod.Get) return null;

        string key = GetCacheKey(request);
        SemaphoreSlim fileLock = GetFileLock(this.file);
        await fileLock.WaitAsync().ConfigureAwait(false);

        try
        {
            if (!this.cache.TryGetValue(key, out Entry? entry)) return null;

            Dictionary<string, Uri> links = entry.Links.ToDictionary(p => p.Key, p => new Uri(p.Value));
            ApiInfo apiInfo = new(links, [..entry.OAuthScopes], [..entry.AcceptedOAuthScopes], entry.ETag, null, TimeSpan.FromTicks(entry.ServerTimeDifferenceTicks));
            return new CachedResponse.V1(entry.Body, new Dictionary<string, string>(entry.Headers), apiInfo, entry.StatusCode, entry.ContentType);
        }
        finally
        {
            fileLock.Release();
        }
    }

    /// <summary>
    /// Updates the cache with the given response
    /// </summary>
    /// <param name="request">Request to update the cache for</param>
    /// <param name="cachedResponse">Response to insert in the cache</param>
    public async Task SetAsync(IRequest request, CachedResponse.V1 cachedResponse)
    {
        if (request.Method != HttpMethod.Get || cachedResponse.Body is not null and not string) return;

        string key = GetCacheKey(request);
        Entry entry = new()
        {
            Body = cachedResponse.Body as string,
            Headers = new Dictionary<string, string>(cachedResponse.Headers),
            StatusCode = cachedResponse.StatusCode,
            ContentType = cachedResponse.ContentType,
            ETag = cachedResponse.ApiInfo.Etag,
            Links = cachedResponse.ApiInfo.Links.ToDictionary(p => p.Key, p => p.Value.ToString()),
            OAuthScopes = [..cachedResponse.ApiInfo.OauthScopes],
            AcceptedOAuthScopes = [..cachedResponse.ApiInfo.AcceptedOauthScopes],
            ServerTimeDifferenceTicks = cachedResponse.ApiInfo.ServerTimeDifference.Ticks
        };

        SemaphoreSlim fileLock = GetFileLock(this.file);
        await fileLock.WaitAsync().ConfigureAwait(false);

        string tempPath = $"{this.file.FullName}.{Guid.NewGuid():N}.tmp";
        FileInfo temp = new(tempPath);
        try
        {
            this.cache[key] = entry;

            await using (FileStream writeStream = temp.Create())
            {
                await JsonSerializer.SerializeAsync(writeStream, this.cache, GitHubResponseCacheContext.Default.DictionaryStringEntry).ConfigureAwait(false);
            }

            temp.MoveTo(this.file.FullName, true);
            this.file.Refresh();
        }
        finally
        {
            fileLock.Release();
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    /// <summary>
    /// Tries to load the cache from a file
    /// </summary>
    /// <param name="file">File to load</param>
    /// <param name="cache">Loaded cache, if any</param>
    /// <returns><see langword="true"/> if the cache was loaded, otherwise <see langword="false"/></returns>
    private static bool TryLoadCache(FileInfo file, [NotNullWhen(true)] out Dictionary<string, Entry>? cache)
    {
        if (!file.Exists)
        {
            cache = null;
            return false;
        }

        try
        {
            using FileStream readStream = file.OpenRead();
            cache = JsonSerializer.Deserialize<Dictionary<string, Entry>>(readStream, GitHubResponseCacheContext.Default.DictionaryStringEntry);
            return cache is not null;
        }
        catch
        {
            cache = null;
            return false;
        }
    }

    /// <summary>
    /// Generates a cache key from a given request
    /// </summary>
    /// <param name="request">Request to generate the cache key for</param>
    /// <returns>A SHA256 cache key for the given request</returns>
    internal static string GetCacheKey(IRequest request)
    {
        StringBuilder builder = new(256);

        string requestAddress = new Uri(request.BaseAddress, request.Endpoint).AbsoluteUri;
        builder.Append(request.Method.Method)
               .Append('|')
               .Append(requestAddress.Length)
               .Append(requestAddress);

        foreach ((string key, string value) in request.Parameters.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            builder.Append('|')
                   .Append(key.Length)
                   .Append(key)
                   .Append('=')
                   .Append(value.Length)
                   .Append(value);
        }

        foreach ((string key, string value) in request.Headers.Where(h => !h.Key.Equals("If-None-Match", StringComparison.OrdinalIgnoreCase))
                                                      .OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            builder.Append('|')
                   .Append(key.Length)
                   .Append(key.ToLowerOrdinal())
                   .Append('=')
                   .Append(value.Length)
                   .Append(value);
        }

        string data = builder.ToString();

        Span<byte> bytes = stackalloc byte[Encoding.UTF8.GetByteCount(data)];
        Encoding.UTF8.TryGetBytes(data, bytes, out _);

        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.TryHashData(bytes, hash, out _);

        return Convert.ToHexString(hash);
    }

    /// <summary>
    /// Gets the semaphore for the given file
    /// </summary>
    /// <param name="file">File to get the semaphore for</param>
    /// <returns>The semaphore lock instance for this file</returns>
    internal static SemaphoreSlim GetFileLock(FileInfo file) => FileLocks.GetOrAdd(file.FullName, _ => new SemaphoreSlim(1, 1));
}
