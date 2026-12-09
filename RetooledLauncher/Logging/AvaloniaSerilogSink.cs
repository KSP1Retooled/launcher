using System.Collections.Concurrent;
using System.ComponentModel;
using Avalonia.Logging;

using AvaloniaLevel = Avalonia.Logging.LogEventLevel;
using SerilogLevel  = Serilog.Events.LogEventLevel;

namespace KSP.Retooled.Launcher.App.Logging;

internal sealed class AvaloniaSerilogSink : ILogSink
{
    private static readonly ConcurrentDictionary<string, Serilog.ILogger> Loggers = [];

    /// <inheritdoc />
    public bool IsEnabled(AvaloniaLevel level, string area) => GetLogger(area).IsEnabled(level.SerilogLevel);

    /// <inheritdoc />
    public void Log(AvaloniaLevel level, string area, object? source, string messageTemplate) => Log(level, area, source, messageTemplate, []);

    /// <inheritdoc />
    public void Log(AvaloniaLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
    {
#pragma warning disable CA2254
        // This is a template provided by Avalonia and is intended
        // ReSharper disable once TemplateIsNotCompileTimeConstantProblem
        GetLogger(area).Write(level.SerilogLevel, messageTemplate, propertyValues);
#pragma warning restore CA2254
    }

    private static Serilog.ILogger GetLogger(string area) => Loggers.GetOrAdd(area, a => Serilog.Log.Logger.ForContext("SourceContext", $"Avalonia.{a}"));
}

internal static class LogLevelExtensions
{
    extension(AvaloniaLevel logLevel)
    {
        public SerilogLevel SerilogLevel => logLevel switch
        {
            AvaloniaLevel.Verbose     => SerilogLevel.Verbose,
            AvaloniaLevel.Debug       => SerilogLevel.Debug,
            AvaloniaLevel.Information => SerilogLevel.Information,
            AvaloniaLevel.Warning     => SerilogLevel.Warning,
            AvaloniaLevel.Error       => SerilogLevel.Error,
            AvaloniaLevel.Fatal       => SerilogLevel.Fatal,
            _                         => throw new InvalidEnumArgumentException(nameof(logLevel), (int)logLevel, typeof(AvaloniaLevel))
        };
    }
}
