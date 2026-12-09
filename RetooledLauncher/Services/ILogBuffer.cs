using JetBrains.Annotations;
using ObservableCollections;
using Serilog.Events;

namespace KSP.Retooled.Launcher.App.Services;

[PublicAPI]
public interface ILogBuffer
{
    INotifyCollectionChangedSynchronizedViewList<LogEvent> LogBuffer { get; }
}
