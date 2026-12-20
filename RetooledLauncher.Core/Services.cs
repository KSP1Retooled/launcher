using KSP.Retooled.Launcher.Releases.Octokit;
using KSP.Retooled.Launcher.Utils;
using Microsoft.Extensions.DependencyInjection;
using Octokit;
using Octokit.Caching;
using Octokit.Internal;

namespace KSP.Retooled.Launcher;

public static class Services
{
    extension(IServiceCollection serviceCollection)
    {
        public IServiceCollection AddCoreServices()
        {
            return serviceCollection.AddGitHubServices();
        }

        private IServiceCollection AddGitHubServices()
        {
            const string GITHUB_CLIENT_NAME = "GitHub";
            serviceCollection.AddHttpClient(GITHUB_CLIENT_NAME, client => client.Timeout = TimeSpan.FromMinutes(30))
                             .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15) });

            FileInfo responseCacheFile = new(Path.Combine(LauncherInfo.DataDirectory, "metadata", "github_cache.json"));
            return serviceCollection.AddSingleton<IResponseCache>(new OctokitResponseCache(responseCacheFile))
                                    .AddSingleton<IGitHubClient>(provider =>
                                     {
                                         ProductHeaderValue header = new($"{nameof(KSP)}.{nameof(Retooled)}", LauncherInfo.Version);
                                         IHttpMessageHandlerFactory handlerFactory = provider.GetRequiredService<IHttpMessageHandlerFactory>();
                                         IHttpClient client = new HttpClientAdapter(() => handlerFactory.CreateHandler(GITHUB_CLIENT_NAME));
                                         IConnection connection = new Connection(header, client);
                                         return new GitHubClient(connection)
                                         {
                                             ResponseCache = provider.GetRequiredService<IResponseCache>()
                                         };
                                     });
        }
    }
}
