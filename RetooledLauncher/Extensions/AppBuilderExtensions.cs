using Avalonia;
using KSP.Retooled.Launcher.App.Logging;

namespace KSP.Retooled.Launcher.App.Extensions;

public static class AppBuilderExtensions
{
    extension(AppBuilder appBuilder)
    {
        public AppBuilder LogToSerilog()
        {
            Avalonia.Logging.Logger.Sink = new AvaloniaSerilogSink();
            return appBuilder;
        }
    }
}
