using System.Net.Http.Headers;
using System.Text.Json;
using KSP.Retooled.Launcher.Releases.GitCode;
using KSP.Retooled.Launcher.Releases.GitCode.Models;
using KSP.Retooled.Launcher.Releases.GitHub;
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
    /// <param name="serviceCollection">Service collection instance</param>
    extension(IServiceCollection serviceCollection)
    {
        /// <summary>
        /// Adds the Launcher core services
        /// </summary>
        public IServiceCollection AddCoreServices()
        {
            return serviceCollection.AddGitHubServices()
                                    .AddGitCodeServices();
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
                client.BaseAddress = new Uri("https://api.github.com");
                client.Timeout = TimeSpan.FromMinutes(30);
                client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue(LauncherInfo.USER_AGENT, LauncherInfo.Version));
                client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15) });

            // Create required services
            FileInfo responseCacheFile = new(Path.Combine(LauncherInfo.DataDirectory, "metadata", "github_cache.json"));
            serviceCollection.AddSingleton<IResponseCache>(new GitHubResponseCache(responseCacheFile))
                             .AddRefitGeneratedClient<IGitHubDownloadClient>(null, GITHUB_CLIENT_NAME);

            // Create GitHub client
            return serviceCollection.AddSingleton<IGitHubClient>(provider =>
            {
                // Create Octokit HTTP client
                IHttpMessageHandlerFactory handlerFactory = provider.GetRequiredService<IHttpMessageHandlerFactory>();
                IHttpClient client = new HttpClientAdapter(() => handlerFactory.CreateHandler(GITHUB_CLIENT_NAME));

                // Create GitHub client
                ProductHeaderValue header = new(LauncherInfo.USER_AGENT, LauncherInfo.Version);
                IConnection connection = new Connection(header, client);
                return new GitHubClient(connection)
                {
                    ResponseCache = provider.GetRequiredService<IResponseCache>()
                };
            });
        }

        /// <summary>
        /// Adds the GitCode specific services
        /// </summary>
        private IServiceCollection AddGitCodeServices()
        {
            // Create HTTP client
            const string GITCODE_CLIENT_NAME = "GitCode";
            serviceCollection.AddHttpClient(GITCODE_CLIENT_NAME, client =>
            {
                client.BaseAddress = new Uri("https://api.gitcode.com/api/v5");
                client.Timeout = TimeSpan.FromMinutes(30);
                client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue(LauncherInfo.USER_AGENT, LauncherInfo.Version));
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15) });

            // Create refit client
            RefitSettings refitSettings = new()
            {
                ContentSerializer = new SystemTextJsonContentSerializer(new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
                    TypeInfoResolver     = GitCodeJsonContext.Default
                })
            };

            return serviceCollection.AddRefitGeneratedClient<IGitCodeClient>(refitSettings, GITCODE_CLIENT_NAME)
                                    .Services;
        }
    }
}
