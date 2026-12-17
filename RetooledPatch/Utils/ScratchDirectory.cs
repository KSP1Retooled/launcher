namespace KSP.Retooled.Patch.Utils;

/// <summary>
/// A directory for temporary files, which is deleted with everything in it when
/// it is disposed.
/// </summary>
internal sealed class ScratchDirectory : IDisposable
{
    private ScratchDirectory(string path) => this.Path = path;

    public string Path { get; }

    /// <summary>
    /// Creates an empty directory at <paramref name="path"/>, deleting anything
    /// that is already there.
    /// </summary>
    public static ScratchDirectory Create(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, true);
        }

        Directory.CreateDirectory(path);
        return new ScratchDirectory(path);
    }

    /// <summary>
    /// Creates a new directory in the system's temporary folder.
    /// </summary>
    public static ScratchDirectory CreateTemp(string prefix) =>
        new(Directory.CreateTempSubdirectory(prefix).FullName);

    public void Dispose()
    {
        if (Directory.Exists(this.Path))
        {
            Directory.Delete(this.Path, true);
        }
    }
}
