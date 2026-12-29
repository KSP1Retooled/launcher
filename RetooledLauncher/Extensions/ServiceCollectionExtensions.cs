using System.Net.Http.Headers;
using KSP.Retooled.Launcher.App.Services;
using KSP.Retooled.Launcher.App.ViewModels.Dialogs;
using KSP.Retooled.Launcher.App.ViewModels.Windows;
using KSP.Retooled.Launcher.Settings;
using KSP.Retooled.Launcher.Utils;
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
                                    .AddSingleton<ILauncherService, AvaloniaLauncherService>();
        }

        public IServiceCollection AddRetooledViewModels()
        {
            return serviceCollection.AddTransient<MainViewModel>()
                                    .AddTransient<SettingsViewModel>()
                                    .AddTransient<PromptViewModel>();
        }

        public IServiceCollection AddRetooledLogging()
        {
            return serviceCollection.AddLogging(builder =>
            {
                builder.AddSerilog(Log.Logger);
            });
        }

        public IServiceCollection AddRetooledHttpClients()
        {
            return serviceCollection.AddHttpClient<MainViewModel>(client =>
            {
                client.Timeout = TimeSpan.FromMinutes(30);
                client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue(LauncherInfo.USER_AGENT, LauncherInfo.Version));
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                ConnectTimeout = TimeSpan.FromSeconds(15)
            })
            .Services;
        }
    }
}
