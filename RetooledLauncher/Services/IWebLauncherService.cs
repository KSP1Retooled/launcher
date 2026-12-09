using JetBrains.Annotations;

namespace KSP.Retooled.Launcher.App.Services;

[PublicAPI]
public interface IWebLauncherService
{
    /// <summary>
    /// Opens <paramref name="url"/> in the browser: false if that did not work.
    /// </summary>
    Task<bool> OpenUrlAsync(string url);
}
