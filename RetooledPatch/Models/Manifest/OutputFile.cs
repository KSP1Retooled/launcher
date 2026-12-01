namespace KSP.Retooled.Patch.Models.Manifest;

/// <summary>
/// A file in the retooled install, or a file inside a bundle that the apply
/// rebuilds. A file inside a rebuilt bundle has a path of the form
/// <c>[path-to-bundle]/[path-in-bundle]</c>, and it goes into the bundle instead of
/// into the install.
/// </summary>
public sealed class OutputFile
{
    public string Path { get; set; } = string.Empty;

    public long Size { get; set; }

    /// <summary>
    /// Null when this output is a bundle that the apply rebuilds (see <see
    /// cref="Bundle"/>).
    /// </summary>
    public string? Sha256 { get; set; }

    /// <summary>
    /// Set when this output is a compressed bundle that the apply rebuilds from
    /// the entry outputs under its path. Such an output has no recipes, size or
    /// hash.
    /// </summary>
    public BundleLayout? Bundle { get; set; }

    /// <summary>
    /// Index into <see cref="PatchManifest.Components"/>.
    /// </summary>
    public int Component { get; set; }

    /// <summary>
    /// An ELF or Mach-O binary or a script, given the executable mode on Linux and macOS.
    /// </summary>
    public bool Executable { get; set; }

    public List<Recipe> Recipes { get; set; } = [];
}
