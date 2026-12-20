using System.Net.Http.Headers;
using KSP.Retooled.Launcher.Releases.Octokit;
using KSP.Retooled.Launcher.Utils;
using Microsoft.Extensions.DependencyInjection;
using Octokit;
using Octokit.Caching;
using Octokit.Internal;
using Refit;

using ProductHeaderValue = Octokit.ProductHeaderValue;

namespace KSP.Retooled.Launcher;

/// <summary>
/// Launcher core services
/// </summary>
public static class Services
{
    /// <summary>
    /// Launcher UserAgent header value
    /// </summary>
    private const string USER_AGENT = "KSPRetooledLauncher";

    /// <summary>
    /// General Refit settings
    /// </summary>
    private static readonly RefitSettings RefitSettings = new()
    {
        ContentSerializer = new SystemTextJsonContentSerializer()
    };

    /// <param name="serviceCollection">Service collection instance</param>
    extension(IServiceCollection serviceCollection)
    {
        /// <summary>
        /// Adds the Launcher core services
        /// </summary>
        public IServiceCollection AddCoreServices()
        {
            return serviceCollection.AddGitHubServices();
        }

        /// <summary>
        /// Adds the GitHub specific services
        /// </summary>
        private IServiceCollection AddGitHubServices()
        {
            // Create HTTP client
            const string GITHUB_CLIENT_NAME = "GitHub";
            serviceCollection.AddHttpClient(GITHUB_CLIENT_NAME, client =>
            {
                client.Timeout = TimeSpan.FromMinutes(30);
                client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue(USER_AGENT, LauncherInfo.Version));
                client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15) });

            // Create required services
            FileInfo responseCacheFile = new(Path.Combine(LauncherInfo.DataDirectory, "metadata", "github_cache.json"));
            serviceCollection.AddSingleton<IResponseCache>(new OctokitResponseCache(responseCacheFile))
                             .AddRefitGeneratedClient<IOctokitDownloadClient>(RefitSettings, GITHUB_CLIENT_NAME);

            // Create GitHub client
            return serviceCollection.AddSingleton<IGitHubClient>(provider =>
            {
                // Create Octokit HTTP client
                IHttpMessageHandlerFactory handlerFactory = provider.GetRequiredService<IHttpMessageHandlerFactory>();
                IHttpClient client = new HttpClientAdapter(() => handlerFactory.CreateHandler(GITHUB_CLIENT_NAME));

                // Create GitHub client
                ProductHeaderValue header = new(USER_AGENT, LauncherInfo.Version);
                IConnection connection = new Connection(header, client);
                return new GitHubClient(connection)
                {
                    ResponseCache = provider.GetRequiredService<IResponseCache>()
                };
            });
        }
    }
}
