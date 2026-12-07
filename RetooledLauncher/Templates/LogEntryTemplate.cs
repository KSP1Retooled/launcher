using Avalonia.Controls;
using Avalonia.Controls.Templates;
using KSP.Retooled.Launcher.App.ViewModels;
using KSP.Retooled.Launcher.App.ViewModels.Controls;
using KSP.Retooled.Launcher.App.Views.Controls;
using Serilog.Events;

namespace KSP.Retooled.Launcher.App.Templates;

public sealed class LogEntryTemplate : IDataTemplate
{
    public Control? Build(object? data)
    {
        if (data is not LogEvent logEvent) return null;

        return new LogEntryControl
        {
            DataContext = new LogEntryViewModel(logEvent)
        };
    }

    public bool Match(object? data) => data is LogEvent;
}
