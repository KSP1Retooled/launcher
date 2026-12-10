using JetBrains.Annotations;

namespace KSP.Retooled.Launcher.App.Services;

[PublicAPI]
public interface ILauncherService
{
    /// <summary>
    /// Opens <paramref name="url"/> in the browser: false if that did not work.
    /// </summary>
    Task<bool> OpenUrlAsync(string url);

    /// <summary>
    /// Opens the given <paramref name="directory"/> in the platform's file explorer.
    /// </summary>
    Task<bool> OpenDirectoryAsync(DirectoryInfo directory);
}
