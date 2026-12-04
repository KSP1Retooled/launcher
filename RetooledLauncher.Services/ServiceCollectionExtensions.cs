using JetBrains.Annotations;
using KSP.Retooled.Launcher.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace RetooledLauncher.Services;

/// <summary>
/// Retooled DI extensions
/// </summary>
[PublicAPI]
public static class ServiceCollectionExtensions
{
    extension(IServiceCollection serviceCollection)
    {
        public IServiceCollection AddRetooledServices()
        {
            serviceCollection.AddSingleton(LauncherSettings.Load());
            return serviceCollection;
        }
    }
}
