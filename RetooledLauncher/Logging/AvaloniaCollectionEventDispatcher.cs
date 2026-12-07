using Avalonia.Threading;
using ObservableCollections;

namespace KSP.Retooled.Launcher.App.Logging;

public sealed class AvaloniaCollectionEventDispatcher : ICollectionEventDispatcher
{
    /// <inheritdoc />
    public void Post(CollectionEventDispatcherEventArgs ev) => Dispatcher.UIThread.Post(ev.Invoke);
}
