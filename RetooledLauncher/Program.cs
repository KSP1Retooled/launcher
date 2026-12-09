using System.Text;
using Avalonia;
using KSP.Retooled.Launcher.App.Extensions;
using KSP.Retooled.Launcher.App.Logging;
using KSP.Retooled.Launcher.Utils;
using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Events;
using Velopack;

namespace KSP.Retooled.Launcher.App;

internal static class Program
{
    /// <summary>
    /// Log path property name
    /// </summary>
    private const string SERILOG_LOG_PATH_PROPERTY = "Serilog:WriteTo:0:Args:path";

    /// <summary>
    /// Default JSON app configuration
    /// </summary>
    private const string DEFAULT_CONFIGURATION =
    """
    {
      "Serilog": {
        "Using": [
          "Serilog.Sinks.File"
        ],
        "MinimumLevel": {
          "Default": "Information",
          "Override": {
            "Avalonia": "Warning",
            "System.Net.Http": "Warning"
          }
        },
        "WriteTo": [
          {
            "Name": "File",
            "Args": {
              "path": "logs/log-.txt",
              "rollingInterval": "Day",
              "retainedFileCountLimit": 7,
              "fileSizeLimitBytes": 10485760,
              "rollOnFileSizeLimit": true
            }
          }
        ],
        "Enrich": [
          "FromLogContext"
        ]
      }
    }
    """;

    /// <summary>
    /// App-wide observable Serilog sink
    /// </summary>
    internal static SerilogObservableSink LogBuffer { get; } = new();

    [STAThread]
    private static int Main(string[] args)
    {
        // Create configuration and fix log path
        IConfiguration configuration = GetConfiguration(out Exception? configurationException);
        string? logPath = configuration[SERILOG_LOG_PATH_PROPERTY];
        if (logPath is not null)
        {
            configuration[SERILOG_LOG_PATH_PROPERTY] = OperatingSystem.IsMacOS()
                                                           ? Path.Combine(LauncherInfo.DataDirectory, logPath) // On MacOS, put the logs in the app data directory
                                                           : Path.Combine(AppContext.BaseDirectory, logPath);  // On Windows and Linux, put the logs in the app directory
        }

        // Setup logger
        Log.Logger = new LoggerConfiguration()
                    .ReadFrom.Configuration(configuration)
                    .WriteTo.Logger(loggerConfiguration =>
                     {
                         loggerConfiguration.WriteTo.Sink(LogBuffer)
                                            .Filter.ByExcluding(logEvent => logEvent.Properties.TryGetValue("SourceContext", out LogEventPropertyValue? value)
                                                                         && value is ScalarValue { Value: string sourceContext }
                                                                         && sourceContext.StartsWith("Avalonia.", StringComparison.OrdinalIgnoreCase));
                     })
                    .CreateLogger();

        // If the configuration raised an exception, log it now
        if (configurationException is not null)
        {
            Log.Error(configurationException, "Error while trying to load app configuration");
        }

        try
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

            // Run app
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception e)
        {
            // Log any fatal errors
            Log.Fatal(e, "Fatal exception while running the Avalonia app");
            return 1;
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }

    /// <summary>
    /// DO NOT REMOVE
    /// Also used by the visual designer
    /// </summary>
    /// <returns>The Avalonia app builder</returns>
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
        catch (Exception e)
        {
            Log.Error(e, "Error while removing application data");
        }
    }

    /// <summary>
    /// Builds the app configuration
    /// </summary>
    /// <param name="configurationException">Any exception raised by the builder</param>
    /// <returns>The built configuration</returns>
    private static IConfiguration GetConfiguration(out Exception? configurationException)
    {
        configurationException = null;
        ConfigurationBuilder builder = new();
        try
        {
            // Add default configuraiton first, json files will override it as needed
            using MemoryStream defaultConfigStream = new(Encoding.UTF8.GetBytes(DEFAULT_CONFIGURATION));
            return builder.SetBasePath(AppContext.BaseDirectory)
                          .AddJsonStream(defaultConfigStream)
                          .AddJsonFile("appsettings.json", optional: true, reloadOnChange: true)
#if DEBUG
                          .AddJsonFile("appsettings.Development.json", optional: true, reloadOnChange: true)
#endif
                          .Build();
        }
        catch (Exception e)
        {
            configurationException = e;
            return builder.Build();
        }
    }
}
