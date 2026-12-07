using KSP.Retooled.Launcher.Services;
using ObservableCollections;
using Serilog.Core;
using Serilog.Events;

namespace KSP.Retooled.Launcher.App.Logging;

public sealed class SerilogObservableSink : ILogEventSink, ILogBuffer, IDisposable
{
    private readonly ObservableFixedSizeRingBuffer<LogEvent> buffer;

    public INotifyCollectionChangedSynchronizedViewList<LogEvent> LogBuffer { get; }

    public SerilogObservableSink(int capacity = 1000)
    {
        this.buffer = new ObservableFixedSizeRingBuffer<LogEvent>(capacity);
        this.LogBuffer = this.buffer.ToNotifyCollectionChanged(new AvaloniaCollectionEventDispatcher());
    }

    /// <inheritdoc />
    public void Emit(LogEvent logEvent)
    {
        if (logEvent.Properties.ContainsKey(AvaloniaSerilogSink.AVALONIA_AREA_PROPERTY)) return;

        this.buffer.AddLast(logEvent);
    }

    /// <inheritdoc />
    public void Dispose() => this.LogBuffer.Dispose();
}
