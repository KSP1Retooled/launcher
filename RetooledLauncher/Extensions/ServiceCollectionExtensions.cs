using KSP.Retooled.Launcher.App.ViewModels;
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
    }
}
