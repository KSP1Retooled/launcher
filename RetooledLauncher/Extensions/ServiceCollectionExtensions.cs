using KSP.Retooled.Launcher.App.Services;
using KSP.Retooled.Launcher.App.ViewModels.Controls;
using KSP.Retooled.Launcher.App.ViewModels.Dialogs;
using KSP.Retooled.Launcher.App.ViewModels.Windows;
using KSP.Retooled.Launcher.Services;
using KSP.Retooled.Launcher.Settings;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace KSP.Retooled.Launcher.App.Extensions;

internal static class ServiceCollectionExtensions
{
    extension(IServiceCollection serviceCollection)
    {
        public IServiceCollection AddRetooledServices()
        {
            return serviceCollection.AddSingleton(LauncherSettings.Load())
                                    .AddSingleton<ILogBuffer>(Program.LogBuffer)
                                    .AddSingleton<IWebLauncherService, AvaloniaWebLauncherService>();
        }

        public IServiceCollection AddRetooledViewModels()
        {
            return serviceCollection.AddTransient<MainViewModel>()
                                    .AddTransient<SettingsViewModel>()
                                    .AddTransient<PromptViewModel>()
                                    .AddTransient<LogEntryViewModel>();
        }

        public IServiceCollection AddRetooledLogging()
        {
            return serviceCollection.AddLogging(builder =>
            {
                builder.AddSerilog(Log.Logger);
            });
        }
    }
}
