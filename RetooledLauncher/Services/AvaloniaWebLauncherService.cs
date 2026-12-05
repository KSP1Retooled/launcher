using Avalonia.Controls;
using KSP.Retooled.Launcher.Services;

namespace KSP.Retooled.Launcher.App.Services;

public sealed class AvaloniaWebLauncherService : IWebLauncherService
{
    /// <inheritdoc />
    public async Task<bool> OpenUrlAsync(string url)
    {
        TopLevel? topLevel = App.GetTopLevel();
        if (topLevel is null || !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)) return false;

        return await topLevel.Launcher.LaunchUriAsync(uri);
    }
}
