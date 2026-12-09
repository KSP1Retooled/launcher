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
        // Has to come first: the installer starts the app with hook arguments, and the process exits inside Run().
        // Elsewhere, replacing the app can need an admin prompt, which should not appear unasked at every start.
        VelopackApp velopack = VelopackApp.Build().SetAutoApplyOnStartup(OperatingSystem.IsWindows());

        // Only Windows has an uninstaller to run hooks
        if (OperatingSystem.IsWindows())
        {
            velopack.OnBeforeUninstallFastCallback(_ => RemoveData());
        }

        velopack.Run();

        // Create configuration and fix log path
        IConfiguration configuration = GetConfiguration(out Exception? configurationException);
        string? logPath = configuration[SERILOG_LOG_PATH_PROPERTY];
        if (logPath is not null)
        {
            configuration[SERILOG_LOG_PATH_PROPERTY] = Path.Combine(LauncherInfo.DataDirectory, logPath);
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
            Console.Error.WriteLine($"Velopack error while removing application data\n[{e.GetType().Name}]: {e.Message}\n{e.StackTrace}");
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
        IConfigurationBuilder builder = new ConfigurationBuilder();
        IConfiguration configuration = builder.Build();

        try
        {
            // Build separately with only the default file
            using MemoryStream defaultConfigStream = new(Encoding.UTF8.GetBytes(DEFAULT_CONFIGURATION));
            builder = builder.AddJsonStream(defaultConfigStream);
            configuration = builder.Build();

            // Rebuild with appsettings files, will override default configuration previously set
            configuration = builder.SetBasePath(AppContext.BaseDirectory)
                                   .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
#if DEBUG
                                   .AddJsonFile("appsettings.Development.json", optional: true, reloadOnChange: false)
#endif
                                   .Build();
        }
        catch (Exception e)
        {
            // Cache exception for future logging
            configurationException = e;
        }

        return configuration;
    }
}
