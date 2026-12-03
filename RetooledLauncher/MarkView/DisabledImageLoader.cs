using Avalonia.Media;
using MarkView.Avalonia.Extensions;

namespace KSP.Retooled.Launcher.App.MarkView;

internal sealed class DisabledImageLoader : IImageLoader
{
    /// <inheritdoc />
    public bool CanLoad(string url) => true;

    /// <inheritdoc />
    public Task<IImage?> LoadAsync(string url, CancellationToken cancellationToken = default) => Task.FromResult<IImage?>(null);
}
