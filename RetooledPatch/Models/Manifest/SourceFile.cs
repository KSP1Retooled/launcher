namespace KSP.Retooled.Patch.Models.Manifest;

/// <summary>
/// A stock file as one or more source installs have it.
/// </summary>
public sealed class SourceFile
{
    /// <summary>
    /// An install-relative path.
    /// </summary>
    ///
    /// <remarks>
    /// This can also be used for files contained within an asset bundle. In
    /// that case it will be <c>[path-to-bundle]/[path-in-bundle]</c>.
    /// </remarks>
    public string Path { get; set; } = string.Empty;

    public long Size { get; set; }

    public string Sha256 { get; set; } = string.Empty;
}
