using KSP.Retooled.Launcher.Settings;

namespace KSP.Retooled.Launcher.Releases;

/// <summary>
/// A file attached to a release; <see cref="Sha256"/> is GitHub's asset digest when it has one.
/// </summary>
public sealed record ReleaseAsset(string Name, long Size, string? Sha256, long ID = 0L, ReleaseMirror Mirror = ReleaseMirror.GITHUB)
{
    public string? Sha256
    {
        get;
        init => field = GetSha256(value);
    } = GetSha256(Sha256);

    /// <summary>
    /// Extracts the SHA256 from the digest field
    /// </summary>
    private static string? GetSha256(string? digest)
    {
        const string HEADER = "sha256:";
        if (string.IsNullOrEmpty(digest)) return digest;

        ReadOnlySpan<char> digestSpan = digest;
        if (!digestSpan.StartsWith(HEADER, StringComparison.OrdinalIgnoreCase)) return digest;

        Span<char> trimmedDigest = stackalloc char[digestSpan.Length - HEADER.Length];
        digestSpan[HEADER.Length..].ToLowerOrdinal(trimmedDigest);
        return trimmedDigest.ToString();
    }
}
