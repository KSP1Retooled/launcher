using System.Collections.Frozen;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Serilog.Events;

namespace KSP.Retooled.Launcher.App.ViewModels.Controls;

public sealed partial class LogEntryViewModel : ViewModelBase
{
    private static FrozenDictionary<LogEventLevel, IBrush> LogLevelBrushes { get; } = new Dictionary<LogEventLevel, IBrush>
    {
        [LogEventLevel.Verbose]     = Brushes.DimGray,
        [LogEventLevel.Debug]       = Brushes.DarkCyan,
        [LogEventLevel.Information] = Brushes.DarkGreen,
        [LogEventLevel.Warning]     = Brushes.DarkOrange,
        [LogEventLevel.Error]       = Brushes.Firebrick,
        [LogEventLevel.Fatal]       = Brushes.Red,
    }.ToFrozenDictionary();

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    public DateTimeOffset Timestamp { get; } = DateTimeOffset.Now;

    public string Level { get; } = "Debug";

    public string Message { get; } = "Some log message";

    public IBrush LevelBrush { get; } = Brushes.DarkGreen;

    public bool CanExpand { get; }

    public string ExceptionDetails { get; } = "Some exception\nAt some place\nAt some time";

    public LogEntryViewModel() { }

    public LogEntryViewModel(LogEvent logEvent)
    {
        this.Timestamp = logEvent.Timestamp.ToLocalTime();
        this.Level = logEvent.Level.ToString();
        this.Message = logEvent.RenderMessage();
        this.LevelBrush = LogLevelBrushes.TryGetValue(logEvent.Level, out IBrush? brush) ? brush : Brushes.DarkGreen;
        this.CanExpand = logEvent.Level is LogEventLevel.Error or LogEventLevel.Fatal && logEvent.Exception is not null;
        this.ExceptionDetails = this.CanExpand ? logEvent.Exception!.ToString() : string.Empty;
    }
}
