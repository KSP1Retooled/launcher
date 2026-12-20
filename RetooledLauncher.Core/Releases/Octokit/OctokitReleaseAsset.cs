using System.Diagnostics;
using System.Globalization;
using JetBrains.Annotations;
using Octokit;

namespace KSP.Retooled.Launcher.Releases.Octokit;

/// <summary>
/// This is mostly entire copied from https://github.com/octokit/octokit.net/blob/main/Octokit/Models/Response/ReleaseAsset.cs
/// </summary>
[PublicAPI, DebuggerDisplay("{DebuggerDisplay,nq}")]
public class OctokitReleaseAsset
{
    public OctokitReleaseAsset() { }

    public OctokitReleaseAsset(string url, long id, string nodeId, string name, string label, string state, string contentType, int size, int downloadCount,
                               DateTimeOffset createdAt, DateTimeOffset updatedAt, string browserDownloadUrl, Author uploader, string? digest)
    {
        this.Url = url;
        this.Id = id;
        this.NodeId = nodeId;
        this.Name = name;
        this.Label = label;
        this.State = state;
        this.ContentType = contentType;
        this.Size = size;
        this.DownloadCount = downloadCount;
        this.CreatedAt = createdAt;
        this.UpdatedAt = updatedAt;
        this.BrowserDownloadUrl = browserDownloadUrl;
        this.Uploader = uploader;
        this.Digest = digest;
    }

    public string? Url { get; private set; }

    public long Id { get; private set; }

    /// <summary>
    /// GraphQL Node Id
    /// </summary>
    public string? NodeId { get; private set; }

    public string? Name { get; private set; }

    public string? Label { get; private set; }

    public string? State { get; private set; }

    public string? ContentType { get; private set; }

    public int Size { get; private set; }

    public int DownloadCount { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public string? BrowserDownloadUrl { get; private set; }

    public Author? Uploader { get; private set; }

    public string? Digest { get; private set; }

    internal string DebuggerDisplay => string.Format(CultureInfo.InvariantCulture, "Name: {0} CreatedAt: {1}", this.Name, this.CreatedAt);
}
