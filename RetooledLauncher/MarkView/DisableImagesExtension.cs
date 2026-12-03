using MarkView.Avalonia.Extensions;
using MarkView.Avalonia.Rendering;

namespace KSP.Retooled.Launcher.App.MarkView;

internal class DisableImagesExtension : IMarkViewExtension
{
    /// <inheritdoc />
    public void Register(AvaloniaRenderer renderer)
    {
        renderer.ImageLoaders.Clear();
        renderer.ImageLoaders.Add(new DisabledImageLoader());
    }
}
