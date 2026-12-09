using KSP.Retooled.Launcher.App.Services;
using ObservableCollections;
using Serilog.Core;
using Serilog.Events;

namespace KSP.Retooled.Launcher.App.Logging;

public sealed class SerilogObservableSink : ILogEventSink, ILogBuffer, IDisposable
{
    private readonly ObservableFixedSizeRingBuffer<LogEvent> buffer;

    public INotifyCollectionChangedSynchronizedViewList<LogEvent> LogBuffer { get; }

    public SerilogObservableSink(int capacity = 500)
    {
        this.buffer = new ObservableFixedSizeRingBuffer<LogEvent>(capacity);
        this.LogBuffer = this.buffer.ToNotifyCollectionChanged(new AvaloniaCollectionEventDispatcher());
    }

    /// <inheritdoc />
    public void Emit(LogEvent logEvent) => this.buffer.AddLast(logEvent);

    /// <inheritdoc />
    public void Dispose() => this.LogBuffer.Dispose();
}
