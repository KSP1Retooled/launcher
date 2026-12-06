using KSP.Retooled.Launcher.App.Services;
using KSP.Retooled.Launcher.App.ViewModels;
using KSP.Retooled.Launcher.Services;
using KSP.Retooled.Launcher.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace KSP.Retooled.Launcher.App.Extensions;

internal static class ServiceCollectionExtensions
{
    extension(IServiceCollection serviceCollection)
    {
        public IServiceCollection AddRetooledViewModels()
        {
            return serviceCollection.AddTransient<MainViewModel>()
                                    .AddTransient<SettingsViewModel>()
                                    .AddTransient<PromptViewModel>();
        }

        public IServiceCollection AddRetooledServices()
        {
            return serviceCollection.AddSingleton(LauncherSettings.Load())
                                    .AddSingleton<IWebLauncherService, AvaloniaWebLauncherService>();
        }
    }
}
