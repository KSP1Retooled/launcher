using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using JetBrains.Annotations;
using Octokit;

namespace KSP.Retooled.Launcher.Releases.Octokit;

/// <summary>
/// This is mostly entirely copied from https://github.com/octokit/octokit.net/blob/main/Octokit/Models/Response/Release.cs
/// </summary>
[PublicAPI, DebuggerDisplay("{DebuggerDisplay,nq}")]
public class OctokitRelease
{
    public OctokitRelease() { }

    public OctokitRelease(string url, string htmlUrl, string assetsUrl, string uploadUrl, long id, string nodeId, string tagName, string targetCommitish, string name, string body,
                          bool draft, bool prerelease, DateTimeOffset createdAt, DateTimeOffset? publishedAt, Author author, string tarballUrl, string zipballUrl,
                          IReadOnlyList<OctokitReleaseAsset> assets)
    {
        this.Url = url;
        this.HtmlUrl = htmlUrl;
        this.AssetsUrl = assetsUrl;
        this.UploadUrl = uploadUrl;
        this.Id = id;
        this.NodeId = nodeId;
        this.TagName = tagName;
        this.TargetCommitish = targetCommitish;
        this.Name = name;
        this.Body = body;
        this.Draft = draft;
        this.Prerelease = prerelease;
        this.CreatedAt = createdAt;
        this.PublishedAt = publishedAt;
        this.Author = author;
        this.TarballUrl = tarballUrl;
        this.ZipballUrl = zipballUrl;
        this.Assets = assets;
    }

    [SuppressMessage("Microsoft.Design", "CA1054:UriParametersShouldNotBeStrings", MessageId = "0#")]
    public OctokitRelease(string uploadUrl)
    {
        this.UploadUrl = uploadUrl;
    }

    public string? Url { get; private set; }

    public string? HtmlUrl { get; private set; }

    public string? AssetsUrl { get; private set; }

    public string? UploadUrl { get; private set; }

    public long Id { get; private set; }

    /// <summary>
    /// GraphQL Node Id
    /// </summary>
    public string? NodeId { get; private set; }

    public string? TagName { get; private set; }

    public string? TargetCommitish { get; private set; }

    public string? Name { get; private set; }

    public string? Body { get; private set; }

    public bool Draft { get; private set; }

    public bool Prerelease { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public Author? Author { get; private set; }

    public string? TarballUrl { get; private set; }

    public string? ZipballUrl { get; private set; }

    public IReadOnlyList<OctokitReleaseAsset>? Assets { get; private set; }

    internal string DebuggerDisplay => string.Format(CultureInfo.InvariantCulture, "Name: {0} PublishedAt: {1}", this.Name, this.PublishedAt);
}
