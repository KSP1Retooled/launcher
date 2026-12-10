using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace KSP.Retooled.Launcher.App.Services;

public sealed class AvaloniaLauncherService : ILauncherService
{
    /// <inheritdoc />
    public async Task<bool> OpenUrlAsync(string url)
    {
        TopLevel? topLevel = App.GetTopLevel();
        if (topLevel is null || !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)) return false;

        return await topLevel.Launcher.LaunchUriAsync(uri);
    }

    /// <inheritdoc />
    public async Task<bool> OpenDirectoryAsync(DirectoryInfo directory)
    {
        TopLevel? topLevel = App.GetTopLevel();
        if (topLevel is null || !directory.Exists) return false;

        return await topLevel.Launcher.LaunchDirectoryInfoAsync(directory);
    }
}
