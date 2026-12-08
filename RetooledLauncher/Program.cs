using Avalonia;
using KSP.Retooled.Launcher.App.Extensions;
using KSP.Retooled.Launcher.App.Logging;
using KSP.Retooled.Launcher.Utils;
using Microsoft.Extensions.Configuration;
using Serilog;
using Velopack;

namespace KSP.Retooled.Launcher.App;

internal static class Program
{
    private const string SERILOG_LOG_PATH_PROPERTY = "Serilog:WriteTo:0:Args:path";

    internal static SerilogObservableSink LogBuffer { get; } = new();

    [STAThread]
    private static int Main(string[] args)
    {
        // Has to come first: the installer starts the app with hook arguments, and the process exits inside Run().
        // Elsewhere, replacing the app can need an admin prompt, which should not appear unasked at every start.
        VelopackApp velopack = VelopackApp.Build().SetAutoApplyOnStartup(OperatingSystem.IsWindows());

        // Only Windows has an uninstaller to run hooks
        if (OperatingSystem.IsWindows())
        {
            velopack.OnBeforeUninstallFastCallback(_ => RemoveData());
        }

        velopack.Run();

        IConfigurationRoot configuration = new ConfigurationBuilder()
                                          .SetBasePath(AppContext.BaseDirectory)
                                          .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
#if DEBUG
                                          .AddJsonFile("appsettings.Development.json", optional: true, reloadOnChange: true)
#endif
                                          .Build();

        string logPath = configuration[SERILOG_LOG_PATH_PROPERTY] ?? Path.Combine("logs", "log-.txt");
        if (OperatingSystem.IsMacOS())
        {
            // On MacOS, put the logs in the app data directory
            configuration[SERILOG_LOG_PATH_PROPERTY] = Path.Combine(LauncherInfo.DataDirectory, logPath);
        }
        else
        {
            // On Windows and Linux, put the logs in the app directory
            configuration[SERILOG_LOG_PATH_PROPERTY] = Path.Combine(AppContext.BaseDirectory, logPath);
        }

        Log.Logger = new LoggerConfiguration()
                    .ReadFrom.Configuration(configuration)
                    .WriteTo.Logger(loggerConfiguration =>
                     {
                         loggerConfiguration.Filter.ByExcluding("StartsWith(SourceContext, 'Avalonia.')")
                                            .WriteTo.Sink(LogBuffer);
                     })
                    .CreateLogger();

        try
        {
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception e)
        {
            Log.Fatal(e, "Fatal exception while running the Avalonia app");
            return 1;
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }

    // Also used by the visual designer
    private static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
                                                              .UsePlatformDetect()
                                                              .WithInterFont()
                                                              .WithDataAnnotationsValidation()
                                                              .LogToSerilog();

    /// <summary>
    /// Velopack removes only its own folder, so the settings and patch cache would outlive the launcher. Patched games
    /// keep their stock files in %ksp%/.retooled, so they don't need the cache to be restored. A file that can't be
    /// deleted must not stop the uninstall.
    /// </summary>
    private static void RemoveData()
    {
        try
        {
            if (Directory.Exists(LauncherInfo.DataDirectory))
            {
                Directory.Delete(LauncherInfo.DataDirectory, true);
            }

            string? parent = Path.GetDirectoryName(LauncherInfo.DataDirectory);
            if (parent is not null && Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any())
            {
                Directory.Delete(parent);
            }
        }
        catch (Exception)
        {
            // ignored
        }
    }
}
